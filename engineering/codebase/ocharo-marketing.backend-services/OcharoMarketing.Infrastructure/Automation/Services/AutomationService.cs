using System.Globalization;
using System.Text.RegularExpressions;
using OcharoMarketing.Application.Automation.Enums;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Automation.Repositories;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Posts.Constants;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Core;
using OcharoMarketing.Domain.Core.Constants;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Infrastructure.Products.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Automation.Services;

/// <summary>Keeps the posting rhythm and creates posts from products and stories; slots only create plans.</summary>
public sealed partial class AutomationService(
    IAutomationRepository repository,
    IPostRepository posts,
    IProductRepository products,
    IMarketingRepository workspace,
    MarketingService marketing,
    ICardRenderingService cards,
    TimeProvider time)
{
    public static readonly IReadOnlyDictionary<string, string> DefaultTemplates = new Dictionary<string, string>
    {
        [
            "uz"] =
                "{name}\n\nMato: {fabric}\nBezak: {decoration}\nO‘lchamlar: {sizes}\nMavjud: "
                    + "{available}\nNarx: {price}\n\nBuyurtma va savollar uchun yozing.",
        [
            "ru"] =
                "{name}\n\nТкань: {fabric}\nОтделка: {decoration}\nРазмеры: {sizes}\nВ "
                    + "наличии: {available}\nЦена: {price}\n\nПишите нам для заказа и "
                    + "вопросов.",
        [
            "en"] =
                "{name}\n\nFabric: {fabric}\nDetails: {decoration}\nSizes: {sizes}\nAvailable: "
                    + "{available}\nPrice: {price}\n\nMessage us to order.",
    };

    public async Task<AutomationSettingsModel> GetAsync(CancellationToken ct) =>
        await repository.FindSettingsAsync(ct) ?? Default();

    public async Task<AutomationSettingsModel> SaveAsync(AutomationSettingsModel settings, CancellationToken ct)
    {
        if (settings.Slots.Length > 40)
            throw new AppException(MarketingErrors.Invalid("Keep at most 40 posting slots."));
        foreach (var slot in settings.Slots)
        {
            if (!ChannelConstants.Slot.Contains(slot.Channel))
                throw new AppException(
                    MarketingErrors.Invalid(
                        "Slots support Instagram, Telegram and X; WhatsApp is customer messaging."));
            if (slot.Days.Length == 0 || slot.Days.Any(d => d is < 1 or > 7))
                throw new AppException(MarketingErrors.Invalid("Choose weekdays 1 (Monday) to 7 (Sunday)."));
            if (!TimeOnly.TryParseExact(slot.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new AppException(MarketingErrors.Invalid("Use HH:mm time for slots."));
        }

        if (!cards.GetPresets().Any(p => p.Id == settings.DefaultPresetId))
            throw new AppException(MarketingErrors.Invalid("Choose an existing card preset."));
        if (settings.DefaultChannels.Length == 0 || settings.DefaultChannels.Except(ChannelConstants.Posting).Any())
            throw new AppException(MarketingErrors.Invalid("Choose supported default channels."));
        if (settings.CaptionTemplates.Any(t => t.Value.Length > 4000 || !IsLocale(t.Key)))
            throw new AppException(MarketingErrors.Invalid("Templates are uz/ru/en and under 4000 characters."));
        if (settings.AutoSyncHours is < 0 or > 168)
            throw new AppException(
                MarketingErrors.Invalid("Automatic catalogue sync runs every 1–168 hours (0 turns it off)."));
        if (settings.AutoFillDays is < 0 or > 60)
            throw new AppException(
                MarketingErrors.Invalid("Automatic planning looks 1–60 days ahead (0 turns it off)."));
        var normalized = settings with
        {
            Slots = settings.Slots
                .Select(
                    s =>
                        s with
                        {
                            Id = string.IsNullOrWhiteSpace(s.Id) ? Guid.NewGuid().ToString("N")[..8] : s.Id,
                            Days = s.Days.Distinct().Order().ToArray()
                        })
                .ToArray(),
        };
        return await repository.SaveSettingsAsync(normalized, settings.Revision, ct);
    }

    /// <summary>Plans approved drafts into the next free slots of each of their channels.</summary>
    /// <param name="days">How many days ahead to plan.</param>
    /// <param name="ct">Token to stop the fill.</param>
    public async Task<SlotFillOutcomeModel> FillAsync(int days, CancellationToken ct) =>
        await TryFillAsync(days, ct) ?? throw new AppException(MarketingErrors.WorkspaceBusy());

    /// <summary>Plans approved drafts into free slots; null while another fill runs.</summary>
    /// <param name="days">How many days ahead to plan.</param>
    /// <param name="ct">Token to stop the fill.</param>
    public async Task<SlotFillOutcomeModel?> TryFillAsync(int days, CancellationToken ct)
    {
        if (days is < 1 or > 60) throw new AppException(MarketingErrors.Invalid("Plan between 1 and 60 days ahead."));

        // Free slots are read, then taken: two fills at once would plan one draft twice.
        await using var lease = await repository.TryAcquireAsync(AutomationWorkType.SlotFill, ct);
        if (lease is null) return null;

        var settings = await GetAsync(ct);
        var now = time.GetUtcNow();
        var schedules = (await posts.GetSchedulesAsync(ct)).Where(s => s.Status != ScheduleStatus.Cancelled).ToList();
        var taken = schedules.Select(s => (s.Channel, s.ScheduledAt.ToUnixTimeSeconds() / 60)).ToHashSet();
        var covered = schedules.Select(s => (s.DraftId, s.Channel)).ToHashSet();
        var free = settings.Slots
            .Where(s => s.Enabled)
            .SelectMany(slot => Occurrences(slot, now, days).Select(at => (slot.Channel, At: at)))
            .Where(x => !taken.Contains((x.Channel, x.At.ToUnixTimeSeconds() / 60)))
            .GroupBy(x => x.Channel)
            .ToDictionary(g => g.Key, g => new Queue<DateTimeOffset>(g.Select(x => x.At).Distinct().Order()));
        var withdrawn = (await products.GetProductsAsync(ct))
            .Where(product => product.WithdrawnAt is not null)
            .Select(product => product.Id)
            .ToHashSet();
        var planned = new List<string>();
        var skipped = new List<SkippedSlotModel>();
        var drafts = (await posts.GetDraftsAsync(ct))
            .Where(d => d.ApprovedRevision == d.Revision)
            .OrderBy(d => d.UpdatedAt);
        foreach (var draft in drafts)
        foreach (var channel in draft.Channels.Where(ChannelConstants.Slot.Contains))
        {
            if (covered.Contains((draft.Id, channel))) continue;
            if (withdrawn.Contains(draft.ProductId))
            {
                skipped.Add(Skip(draft, channel, "the catalogue no longer lists its product."));
                continue;
            }

            if (!free.TryGetValue(channel, out var queue) || !queue.TryPeek(out var at))
            {
                skipped.Add(Skip(draft, channel, "no free slot."));
                continue;
            }

            try
            {
                var schedule = await marketing.ScheduleAsync(
                    draft.Id,
                    new ScheduleInput(draft.Revision, channel, at),
                    ct);
                queue.Dequeue();
                planned.Add(schedule.Id);
                covered.Add((draft.Id, channel));
            }
            catch (AppException exception)
            {
                // A draft edited meanwhile keeps its slot free for the next one.
                skipped.Add(Skip(draft, channel, exception.Error.Message));
            }
        }

        return new SlotFillOutcomeModel { PlannedIds = [.. planned], Skipped = [.. skipped] };
    }

    /// <summary>Tells people what a fill did: its plans and the skipped posts, as they stand now.</summary>
    public async Task<SlotFillReport> ReportAsync(SlotFillOutcomeModel outcome, CancellationToken ct)
    {
        var titles = await posts.GetTitlesAsync([.. outcome.Skipped.Select(x => x.DraftId).Distinct()], ct);
        return new SlotFillReport(
            [.. await posts.GetSchedulesAsync(outcome.PlannedIds, ct)],
            [.. outcome.Skipped.Select(x =>
                $"{titles.GetValueOrDefault(x.DraftId, "A deleted post")} ({x.Channel.ToText()}): {x.Reason}")]);
    }

    private static SkippedSlotModel Skip(DraftModel draft, ChannelType channel, string reason) =>
        new() { DraftId = draft.Id, Channel = channel, Reason = reason };

    /// <summary>Creates one draft per product from the locale's caption template, or none if one is refused.</summary>
    public async Task<DraftModel[]> CreateDraftsAsync(BulkDraftInput input, CancellationToken ct)
    {
        if (input.ProductIds.Length is < 1 or > 60)
            throw new AppException(MarketingErrors.Invalid("Choose between 1 and 60 products."));

        var settings = await GetAsync(ct);
        var brand = await workspace.GetBrandAsync(ct);
        var inputs = new List<DraftInput>();
        foreach (var id in input.ProductIds.Distinct())
            inputs.Add(ToDraftInput(await GetListedProductAsync(id, ct), input, settings, brand));

        return [.. await marketing.CreateDraftRangeAsync(inputs, ct)];
    }

    /// <summary>Creates the draft of a product the catalogue just added, with the saved defaults.</summary>
    /// <param name="productId">The product.</param>
    /// <param name="settings">The settings holding the defaults.</param>
    /// <param name="ct">Token to cancel the write.</param>
    public async Task<DraftModel> CreateNewProductDraftAsync(
        string productId,
        AutomationSettingsModel settings,
        CancellationToken ct)
    {
        var product = await GetListedProductAsync(productId, ct);
        var defaults = new BulkDraftInput(
            [productId],
            settings.DefaultLocale,
            settings.DefaultPresetId,
            settings.DefaultChannels,
            null);
        var draft = ToDraftInput(product, defaults, settings, await workspace.GetBrandAsync(ct));
        return await marketing.SaveDraftAsync(null, draft, ct);
    }

    /// <summary>Reads a product a post may be made from; refuses a missing or withdrawn one.</summary>
    private async Task<ProductModel> GetListedProductAsync(string id, CancellationToken ct)
    {
        var product = await products.FindProductAsync(id, ct)
            ?? throw new AppException(MarketingErrors.NotFound($"Product '{id}' not found."));
        ProductRules.RequireListed(product);
        return product;
    }

    private static DraftInput ToDraftInput(
        ProductModel product,
        BulkDraftInput input,
        AutomationSettingsModel settings,
        BrandModel brand)
    {
        var locale = input.Locale.ToText();
        var template = string.IsNullOrWhiteSpace(input.Template)
            ? settings.CaptionTemplates.GetValueOrDefault(locale) ?? DefaultTemplates[locale]
            : input.Template;
        var caption = Render(template, product, input.Locale, brand);
        if (caption.Length > DraftConstants.MaximumCaptionLength)
            throw new AppException(
                MarketingErrors.Invalid($"The caption of product '{product.Id}' is over 10000 characters."));

        var name = product.Copy?.GetValueOrDefault(locale)?.Name ?? product.Name;
        return new DraftInput(
            DraftTitles.Cut($"{name} · {product.Id}"),
            product.Id,
            input.PresetId,
            input.Locale,
            caption,
            input.Channels,
            [product.HeroAssetId]);
    }

    /// <summary>Renders the saved template for one product and language.</summary>
    public async Task<string> CaptionAsync(string productId, LocaleType locale, CancellationToken ct)
    {
        var product = await products.FindProductAsync(productId, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Product not found."));
        var settings = await GetAsync(ct);
        var template = settings.CaptionTemplates.GetValueOrDefault(locale.ToText())
            ?? DefaultTemplates[locale.ToText()];
        return Render(template, product, locale, await workspace.GetBrandAsync(ct));
    }

    /// <summary>Fills the template's placeholders and drops each line whose value is empty.</summary>
    public static string Render(string template, ProductModel product, LocaleType locale, BrandModel brand)
    {
        var copy = product.Copy?.GetValueOrDefault(locale.ToText());
        var values = new Dictionary<string, string?>
        {
            ["name"] = copy?.Name ?? product.Name,
            ["fabric"] = copy?.Fabric ?? (locale == LocaleType.Uz ? product.Material : null),
            ["decoration"] = copy?.Decoration,
            ["description"] = copy?.Description ?? (locale == LocaleType.Uz ? product.Description : null),
            ["sizes"] = product.Sizes.Length == 0 ? null : string.Join(" · ", product.Sizes),
            ["price"] = Price(product.Price, locale),
            ["wholesale"] = Price(product.WholesalePrice, locale),
            ["brand"] = brand.Name,
            ["id"] = product.Id,
            ["available"] = product.Availability switch
            {
                "in-stock" when product.AvailableSizes is { Length: > 0 } sizes => string.Join(" · ", sizes),
                "made-to-order" =>
                    locale switch
                    {
                        LocaleType.Ru => "под заказ",
                        LocaleType.En => "made to order",
                        _ => "buyurtma asosida",
                    },
                _ => null,
            },
        };
        var lines = template.Replace("\r\n", "\n").Split('\n').Select(line =>
        {
            var keys = Placeholder().Matches(line).Select(m => m.Groups[1].Value).ToList();
            if (keys.Any(k => values.ContainsKey(k) && string.IsNullOrWhiteSpace(values[k]))) return null;
            return Placeholder().Replace(
                line,
                m => values.TryGetValue(m.Groups[1].Value, out var v) ? v ?? "" : m.Value);
        }).OfType<string>();
        return Regex.Replace(string.Join('\n', lines), "\n{3,}", "\n\n").Trim();
    }

    public static string? Price(decimal? value, LocaleType locale)
    {
        if (value is not { } amount) return null;
        var grouped = amount.ToString("N0", CultureInfo.InvariantCulture);
        return locale switch
        {
            LocaleType.Ru => grouped.Replace(',', ' ') + " сум",
            LocaleType.En => grouped + " UZS",
            _ => grouped.Replace(',', ' ') + " so‘m",
        };
    }

    /// <summary>Slot times (UTC) from now through the horizon, at least five minutes ahead.</summary>
    public static IEnumerable<DateTimeOffset> Occurrences(PostingSlotModel slot, DateTimeOffset now, int days)
    {
        var time = TimeOnly.ParseExact(slot.Time, "HH:mm", CultureInfo.InvariantCulture);
        var localToday = TashkentCalendar.DateOf(now);
        for (var offset = 0; offset <= days; offset++)
        {
            var date = localToday.AddDays(offset);
            if (!slot.Days.Contains(TashkentCalendar.WeekdayOf(date))) continue;
            var at = TashkentCalendar.InstantOf(date, time);
            if (at > now.AddMinutes(5)) yield return at;
        }
    }

    public static AutomationSettingsModel Default() => new(
        [
            new PostingSlotModel("tg-evening", ChannelType.Telegram, [1, 3, 5], "19:00", true),
            new PostingSlotModel("ig-evening", ChannelType.Instagram, [2, 4, 6], "20:00", true),
        ],
        DraftNewCatalogueProducts: false,
        DefaultPresetId: "t02-bone",
        DefaultChannels: [ChannelType.Instagram, ChannelType.Telegram],
        DefaultLocale: LocaleType.Uz,
        CaptionTemplates: DefaultTemplates);

    private static bool IsLocale(string key) => VocabularyExtensions.TryParse<LocaleType>(key, out _);

    [GeneratedRegex(@"\{([a-z]+)\}")]
    private static partial Regex Placeholder();
}
