using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Posts.Constants;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Cards;
using OcharoMarketing.Domain.Core.Constants;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Products.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Posts.Services;

/// <summary>Coordinates local draft review, immutable scheduling and deterministic card preparation.</summary>
public sealed class MarketingService(
    IPostRepository posts,
    IProductRepository products,
    IAssetRepository storedAssets,
    IAssetService assets,
    ICardRenderingService cards,
    TimeProvider time)
{
    /// <summary>What a new plan says of itself; true whether or not this run may deliver.</summary>
    private const string PlannedMessage =
        "Saved as a plan. Nothing goes out until it is queued; export the approved revision to post it by hand.";

    public async Task<DraftModel> SaveDraftAsync(string? id, DraftInput input, CancellationToken ct)
    {
        var previous = id is null
            ? null
            : await posts.FindDraftAsync(id, ct)
                ?? throw new AppException(MarketingErrors.NotFound("Draft not found."));
        if (previous is not null && input.ExpectedRevision != previous.Revision)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.StaleRevision,
                "The draft changed. Reload before saving."));
        var draft = await ToDraftAsync(input, previous, ct);
        return await posts.SaveDraftAsync(draft, previous?.Revision, ct, ImagesOf(draft));
    }

    /// <summary>Creates a draft from each input, or none when one is refused.</summary>
    public async Task<IReadOnlyList<DraftModel>> CreateDraftRangeAsync(
        IReadOnlyCollection<DraftInput> inputs,
        CancellationToken ct)
    {
        var drafts = new List<DraftModel>();
        foreach (var input in inputs) drafts.Add(await ToDraftAsync(input, null, ct));
        await posts.CreateDraftRangeAsync(drafts, drafts.SelectMany(ImagesOf).ToArray(), ct);
        return drafts;
    }

    /// <summary>Lists the drafts one request created, as it created them; refuses when none is left.</summary>
    public async Task<IReadOnlyList<DraftModel>> GetCreatedAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        var created = await posts.GetFirstRevisionsAsync(ids, ct);
        return created.Count > 0
            ? created
            : throw new AppException(MarketingErrors.NotFound("The post this request made was deleted."));
    }

    /// <summary>Creates a new draft from another one's current revision, archived or not.</summary>
    public async Task<DraftModel> DuplicateAsync(string id, CancellationToken ct)
    {
        var source = await posts.FindDraftAsync(id, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Draft not found."));
        await ProductRules.FindListedAsync(products, source.ProductId, ct);
        var now = time.GetUtcNow();
        var copy = source with
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = DraftTitles.Cut("Copy of " + source.Title),
            Revision = 1,
            ApprovedRevision = null,
            Status = DraftStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now,
            ArchivedAt = null,
        };
        return await posts.SaveDraftAsync(copy, null, ct, ImagesOf(copy));
    }

    public async Task<DraftModel> ApproveAsync(string id, int expectedRevision, CancellationToken ct)
    {
        var draft = await posts.FindDraftAsync(id, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Draft not found."));
        if (draft.MediaIds.Length == 0 && string.IsNullOrWhiteSpace(draft.Caption))
            throw new AppException(MarketingErrors.Invalid("Review text or select media before approving this draft."));
        await RequireStillListedAsync(draft, ct);
        foreach (var assetId in draft.MediaIds) await assets.ReadAsync(assetId, ct);
        return await posts.ApproveDraftAsync(id, expectedRevision, ct);
    }

    public async Task<ScheduleModel> ScheduleAsync(string id, ScheduleInput input, CancellationToken ct)
    {
        var draft = await posts.FindDraftAsync(id, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Draft not found."));
        if (!draft.Channels.Contains(input.Channel) || !ChannelConstants.Posting.Contains(input.Channel))
            throw new AppException(MarketingErrors.Invalid("Select a channel included in this approved draft."));
        if (input.ScheduledAt <= time.GetUtcNow())
            throw new AppException(MarketingErrors.Invalid("Select a future date and time."));
        await RequireStillListedAsync(draft, ct);
        var schedule = new ScheduleModel(Guid.NewGuid().ToString("N"), id, input.ExpectedRevision, input.Channel,
            input.ScheduledAt.ToUniversalTime(),
            ScheduleStatus.Planned,
            PlannedMessage,
            null,
            draft.Title);
        return await posts.ScheduleAsync(schedule, ct);
    }

    /// <summary>Moves a plan nothing was sent for, with its waiting delivery, to another time.</summary>
    public async Task<ScheduleModel> MoveAsync(
        string id,
        DateTimeOffset expectedAt,
        DateTimeOffset scheduledAt,
        CancellationToken ct)
    {
        var now = time.GetUtcNow();
        if (scheduledAt <= now)
            throw new AppException(MarketingErrors.Invalid("Select a future date and time."));
        return await posts.MoveScheduleAsync(id, expectedAt, scheduledAt, now, ct);
    }

    /// <summary>Returns a draft with the limits it breaks on each of its channels.</summary>
    public async Task<DraftModel> ExplainLimitsAsync(DraftModel draft, CancellationToken ct)
    {
        return draft with { LimitBreaches = await FindBreachesAsync(draft, draft.Channels, ct) };
    }

    /// <summary>Returns a plan with the limits of its channel the planned revision breaks.</summary>
    public async Task<ScheduleModel> ExplainLimitsAsync(ScheduleModel plan, CancellationToken ct)
    {
        var draft = await posts.FindRevisionAsync(plan.DraftId, plan.DraftRevision, ct);
        return draft is null ? plan : plan with { LimitBreaches = await FindBreachesAsync(draft, [plan.Channel], ct) };
    }

    public async Task<byte[]> ExportAtlasAsync(string[] assetIds, CancellationToken ct)
    {
        if (assetIds.Length is < 1 or > 24)
            throw new AppException(MarketingErrors.Invalid("Select between one and twenty-four card images."));
        var origins = (await storedAssets.GetCardOriginsAsync(assetIds, ct))
            .ToDictionary(x => x.AssetId, StringComparer.Ordinal);
        var presets = cards.GetPresets();
        var entries = new List<CardAtlasItem>();
        foreach (var id in assetIds.Distinct())
        {
            var asset = await assets.ReadAsync(id, ct);
            if (asset.Asset.Role != "card" || asset.Asset.ContentType != "image/png")
                throw new AppException(MarketingErrors.Invalid("Atlas exports accept completed PNG card renders."));
            var origin = origins.GetValueOrDefault(id);
            var preset = presets.FirstOrDefault(x => x.Id == origin?.PresetId);
            var title = string.IsNullOrWhiteSpace(origin?.Title) ? origin?.ProductName ?? "Product card" : origin.Title;
            var notes = origin?.ProductName is { } productName
                ? $"{productName} · Compare framing, title readability and product fidelity."
                : "Review framing, title readability and product fidelity.";
            entries.Add(new CardAtlasItem(title, preset?.Name ?? "Product card variation", asset.Bytes, notes));
        }
        return await cards.RenderAtlasPdfAsync(entries, ct);
    }

    public static ScanModel Scan(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 50000)
            throw new AppException(MarketingErrors.Invalid("Paste nonempty source text under 50000 characters."));
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return new ScanModel($"Captured {lines.Length} source lines for review.",
            lines.Take(12).Select(x => x.Length > 300 ? x[..300] + "…" : x).ToArray(),
            [
                "These are pasted-text suggestions, not verified product facts.",
                "Review product identity, material, sizes and prices before adding them to copy."]);
    }

    /// <summary>Builds an input's draft, a new one or the next revision; refuses what a post cannot hold.</summary>
    private async Task<DraftModel> ToDraftAsync(DraftInput input, DraftModel? previous, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Title)
            || input.Title.Length > DraftConstants.MaximumTitleLength
            || input.Caption.Length > DraftConstants.MaximumCaptionLength)
            throw new AppException(
                MarketingErrors.Invalid("Provide a title under 160 characters and caption under 10000 characters."));
        if (input.Channels is null
            || input.Channels.Length == 0
            || input.Channels.Except(ChannelConstants.Posting).Any())
            throw new AppException(MarketingErrors.Invalid("Choose at least one supported channel."));
        var product = await ProductRules.FindListedAsync(products, input.ProductId, ct);
        if (!cards.GetPresets().Any(x => x.Id == input.PresetId))
            throw new AppException(MarketingErrors.NotFound("Preset not found."));
        var mediaIds = (input.MediaIds ?? [product.HeroAssetId]).Distinct().ToArray();
        if (mediaIds.Length > DraftConstants.MaximumImages)
            throw new AppException(MarketingErrors.Invalid("Select at most ten images."));
        if (input.Composition is { } recipe)
        {
            if (!CardCompositionRules.IsTitleValid(recipe.Title)
                || !CardCompositionRules.IsSubtitleValid(recipe.Subtitle))
                throw new AppException(
                    MarketingErrors.Invalid(
                        "Use a card title under 160 characters and supporting text under 200 characters."));
            if (!CardCompositionRules.IsFramingValid(recipe.Scale, recipe.OffsetX, recipe.OffsetY))
                throw new AppException(
                    MarketingErrors.Invalid("The saved composition exceeds the supported framing range."));
            if (recipe.BoundMediaIds is { } bound
                && (bound.Length > DraftConstants.MaximumImages || bound.Any(id => !mediaIds.Contains(id))))
                throw new AppException(MarketingErrors.Invalid("Recipe-bound artwork must be selected in this draft."));
        }
        var now = time.GetUtcNow();
        return new DraftModel(
            previous?.Id ?? Guid.NewGuid().ToString("N"),
            input.Title.Trim(),
            input.ProductId,
            input.PresetId,
            input.Locale, input.Caption, input.Channels.Distinct().ToArray(), mediaIds, (previous?.Revision ?? 0) + 1,
            null, DraftStatus.Draft, previous?.CreatedAt ?? now, now, input.Composition);
    }

    /// <summary>Names every image a draft holds: the selected ones and the fabric of its card.</summary>
    private static string[] ImagesOf(DraftModel draft)
    {
        return draft.Composition?.FabricAssetId is { } fabric ? [.. draft.MediaIds, fabric] : draft.MediaIds;
    }

    /// <summary>Refuses a draft whose product the catalogue withdrew after it was written.</summary>
    private async Task RequireStillListedAsync(DraftModel draft, CancellationToken ct)
    {
        if (await products.FindProductAsync(draft.ProductId, ct) is { } product) ProductRules.RequireListed(product);
    }

    private async Task<IReadOnlyList<ChannelBreachModel>> FindBreachesAsync(
        DraftModel draft,
        ChannelType[] channels,
        CancellationToken ct)
    {
        var images = await storedAssets.GetAssetsAsync(draft.MediaIds, ct);
        return ChannelBreachFinder.Find(draft.Caption, images, channels);
    }
}
