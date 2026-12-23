using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Persistence;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>Covers catalogue sync, caption templates, posting slots and blog-story drafts.</summary>
public sealed class AutomationTests : IAsyncLifetime
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aCfoAAAAASUVORK5CYII=");
    private readonly MarketingDatabase database = new();
    private readonly string blobRoot = Path.Combine(
        Path.GetTempPath(),
        "ocharo-automation-tests",
        Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await database.InitializeAsync();
        await using var db = database.NewContext();
        var (stores, assets, _, _) = Services(db);
        await assets.SaveAsync(Png, "front.png", "Test front", "front", default, "front");
        await stores.Workspace.SeedAsync(new BrandModel("OCHARO", "Asia/Tashkent", null),
            [
                new ProductModel(
                    "nimcha",
                    "Nimcha",
                    "nimcha",
                    "Sintetik",
                    "",
                    "front",
                    ["front"],
                    ["S", "M"],
                    130000m,
                    "UZS",
                    "review",
                    "test",
                    [],
                new Dictionary<string, ProductCopyModel>
                {
                    ["ru"] = new("draft", "Жилет", "Синтетика", null, null)
                },
                100000m)],
                default);
    }

    public async Task DisposeAsync()
    {
        await database.DisposeAsync();
        if (Directory.Exists(blobRoot)) Directory.Delete(blobRoot, true);
    }

    [Fact]
    public void Render_ShouldFillLocaleCopyAndDropEmptyLines()
    {
        var product = new ProductModel(
            "nimcha",
            "Nimcha",
            "nimcha",
            "Sintetik mato",
            "",
            "front",
            ["front"],
            ["S", "M"],
            130000m,
            "UZS",
            "r",
            "t",
            [],
            new Dictionary<string, ProductCopyModel> { ["ru"] = new("draft", "Жилет", null, null, null) });
        var brand = new BrandModel("OCHARO", "Asia/Tashkent", null);

        var uz = AutomationService.Render(AutomationService.DefaultTemplates["uz"], product, LocaleType.Uz, brand);
        var ru = AutomationService.Render(AutomationService.DefaultTemplates["ru"], product, LocaleType.Ru, brand);

        uz.Should().StartWith("Nimcha\n\nMato: Sintetik mato\nO‘lchamlar: S · M\nNarx: 130 000 so‘m");
        uz.Should().NotContain("Bezak");
        ru.Should().StartWith("Жилет\n\nРазмеры: S · M\nЦена: 130 000 сум");
        ru.Should().NotContain("Ткань");
        (AutomationService.Price(130000m, LocaleType.En)).Should().Be("130,000 UZS");
        uz.Should().NotContain("Mavjud");
    }

    [Fact]
    public void Render_ShouldNameSizesFromCatalogueStockOrMadeToOrder()
    {
        var brand = new BrandModel("OCHARO", "Asia/Tashkent", null);
        var inStock = new ProductModel(
            "n",
            "Nimcha",
            "nimcha",
            "",
            "",
            "front",
            ["front"],
            ["S", "M", "L"],
            null,
            "UZS",
            "r",
            "t",
            [],
            Availability: "in-stock", AvailableSizes: ["S", "L"]);
        var toOrder = inStock with { Availability = "made-to-order", AvailableSizes = ["S", "M", "L"] };

        (AutomationService.Render(AutomationService.DefaultTemplates["uz"], inStock, LocaleType.Uz, brand))
            .Should()
            .Contain("Mavjud: S · L");
        (AutomationService.Render(AutomationService.DefaultTemplates["ru"], toOrder, LocaleType.Ru, brand))
            .Should()
            .Contain("В наличии: под заказ");
    }

    [Fact]
    public void Occurrences_ShouldUseTashkentTimeWeekdaysAndHorizon()
    {
        var slot = new PostingSlotModel("s", ChannelType.Telegram, [1, 3], "19:00", true);
        var monday0900Utc = new DateTimeOffset(2026, 9, 28, 9, 0, 0, TimeSpan.Zero); // Monday 14:00 in Tashkent

        var times = AutomationService.Occurrences(slot, monday0900Utc, 7).ToList();

        times
            .Should()
            .Equal(
                [
                    new DateTimeOffset(2026, 9, 28, 14, 0, 0, TimeSpan.Zero),
                    new DateTimeOffset(2026, 9, 30, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 10, 5, 14, 0, 0, TimeSpan.Zero)]);
    }

    [Fact]
    public async Task Fill_ShouldPlanApprovedDraftsIntoFreeSlotsOncePerChannel()
    {
        await using var db = database.NewContext();
        var (stores, _, service, automation) = Services(db);
        var draft = await service.SaveDraftAsync(
            null,
            new DraftInput("Nimcha", "nimcha", "t02-bone", LocaleType.Uz, "Caption",
                [ChannelType.Telegram, ChannelType.Instagram, ChannelType.Whatsapp]),
            default);
        await service.ApproveAsync(draft.Id, draft.Revision, default);
        var unapproved = await service.SaveDraftAsync(
            null,
            new DraftInput("Draft only", "nimcha", "t02-bone", LocaleType.Uz, "Caption", [ChannelType.Telegram]),
            default);
        await automation.SaveAsync(
            AutomationService.Default() with
            {
                Slots = [new PostingSlotModel("", ChannelType.Telegram, [1, 2, 3, 4, 5, 6, 7], "10:00", true)]
            },
            default);

        var first = await automation.ReportAsync(await automation.FillAsync(14, default), default);
        var second = await automation.FillAsync(14, default);
        var schedules = await stores.Posts.GetSchedulesAsync(default);

        var plan = first.Planned.Should().ContainSingle().Which;
        plan.Channel.Should().Be(ChannelType.Telegram);
        plan.Status.Should().Be(ScheduleStatus.Planned);
        first.Skipped.Should().Contain(s => s.Contains("instagram"));
        second.PlannedIds.Should().BeEmpty();
        schedules.Should().NotContain(s => s.DraftId == unapproved.Id);
        (TimeZoneInfo.ConvertTime(plan.ScheduledAt, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tashkent")).Hour)
            .Should()
            .Be(10);
    }

    [Fact]
    public async Task CreateDrafts_ShouldUseTheLocaleTemplateAndHeroImage()
    {
        await using var db = database.NewContext();
        var automation = Services(db).Automation;

        var drafts = await automation.CreateDraftsAsync(
            new BulkDraftInput(["nimcha"], LocaleType.Ru, "t02-bone", [ChannelType.Telegram], null),
            default);

        var draft = drafts.Should().ContainSingle().Which;
        draft.Caption.Should().StartWith("Жилет");
        draft.Caption.Should().Contain("Цена: 130 000 сум");
        draft.MediaIds.Should().Equal(["front"]);
        draft.Status.Should().Be(DraftStatus.Draft);
    }

    [Fact]
    public async Task Sync_ShouldImportCopyPricesAndHashVerifiedImages()
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(Png));
        var feed = new
        {
            products = new object[]
            {
                new
                {
                    id = "baska-v02",
                    name = "Baska",
                    garmentType = "baska",
                    fabric = "Atlas",
                    description = (string?)null,
                    sizes = new[] { "S" },
                    revision = 3,
                    pricing = new { retail = 180000, wholesale = 130000 },
                    locales = new
                    {
                        uz = new { status = "draft", name = "Baska", fabric = "Atlas" },
                        ru = new { status = "draft", name = "Баска" },
                        en = new { status = "approved", name = "Peplum" }
                    },
                    images = new[] { new { role = "cutout", url = "/api/catalogue/media/" + sha, sha256 = sha } },
                },
                new
                {
                    id = "broken",
                    name = "Broken",
                    garmentType = "baska",
                    fabric = (string?)null,
                    description = (string?)null,
                    sizes = Array.Empty<string>(),
                    revision = 1,
                    pricing = (object?)null, locales = new { uz = new { status = "draft", name = "Broken" } },
                    images = new[]
                    {
                        new { role = "cutout", url = "/api/catalogue/media/bad", sha256 = new string('0', 64) }
                    },
                },
            },
        };
        var http = new HttpClient(new StubHandler(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/public/catalogue" => Json(feed),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png) },
        }));
        await using var db = database.NewContext();
        var (stores, assets, _, _) = Services(db);
        var sync = new CatalogueSyncService(
            stores.Products,
            stores.Assets,
            assets,
            http,
            Options.Create(new MarketingOptions { CatalogueBaseUrl = "http://catalogue.test" }));

        var report = await sync.SyncAsync(default);
        var product = await stores.Products.FindProductAsync("baska-v02", default);

        report.Received.Should().Be(2);
        report.NewProductIds.Should().Equal(["baska-v02"]);
        report.Warnings.Should().Contain(w => w.StartsWith("broken"));
        product!.Price.Should().Be(180000m);
        product.WholesalePrice.Should().Be(130000m);
        (product.Copy!["en"].Name).Should().Be("Peplum");
        product.SourceRevision.Should().Be("catalogue:baska-v02:r3");
        (await stores.Assets.FindAssetAsync(product.HeroAssetId, default)).Should().NotBeNull();
    }

    [Fact]
    public async Task Sync_ShouldReadTheSdkEnvelope_WhenPricesAreOmitted()
    {
        // SDK JSON wraps the feed in `data` and leaves out null members: no pricing, no wholesale.
        var sha = Convert.ToHexStringLower(SHA256.HashData(Png));
        var feed = new
        {
            data = new
            {
                products = new object[]
                {
                    new
                    {
                        id = "nimcha-v01", name = "Nimcha", garmentType = "nimcha", sizes = new[] { "M" }, revision = 2,
                        locales = new { uz = new { status = "approved", name = "Nimcha" } },
                        images = new[] { new { role = "cutout", url = "/api/catalogue/media/" + sha, sha256 = sha } },
                    },
                    new
                    {
                        id = "baska-v03", name = "Baska", garmentType = "baska", sizes = new[] { "S" }, revision = 1,
                        pricing = new { retail = 150000 },
                        locales = new { uz = new { status = "approved", name = "Baska" } },
                        images = new[] { new { role = "cutout", url = "/api/catalogue/media/" + sha, sha256 = sha } },
                    },
                },
            },
        };
        var http = new HttpClient(new StubHandler(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/public/catalogue" => Json(feed),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png) },
        }));
        await using var db = database.NewContext();
        var (stores, assets, _, _) = Services(db);
        var options = Options.Create(new MarketingOptions { CatalogueBaseUrl = "http://catalogue.test" });
        var sync = new CatalogueSyncService(stores.Products, stores.Assets, assets, http, options);

        var report = await sync.SyncAsync(default);
        var unpriced = await stores.Products.FindProductAsync("nimcha-v01", default);
        var retailOnly = await stores.Products.FindProductAsync("baska-v03", default);

        report.Received.Should().Be(2);
        unpriced!.Price.Should().BeNull();
        unpriced.WholesalePrice.Should().BeNull();
        retailOnly!.Price.Should().Be(150000m);
        retailOnly.WholesalePrice.Should().BeNull();
    }

    [Fact]
    public async Task StoryDraft_ShouldLinkTheStoryAndBeRemembered()
    {
        const string rss =
            """<?xml version="1.0"?><rss version="2.0"><channel><title>Ocharo Blog</title><item><title>"""
                + """Let one piece lead</title><link>/journal/let-one-piece-lead/</link><description>"""
                + """One statement piece.</description><category>Style</category><pubDate>Mon, 28 Sep 2026 09:00:"""
                + """00 GMT</pubDate></item></channel></rss>""";
        var http = new HttpClient(
            new StubHandler(
                _ =>
                    new HttpResponseMessage(
                        HttpStatusCode.OK) { Content = new StringContent(rss, Encoding.UTF8, "application/rss+xml") }));
        await using var db = database.NewContext();
        var (stores, _, service, _) = Services(db);
        var blog = new BlogStoryService(
            stores.Automation,
            stores.Products,
            service,
            http,
            Options.Create(new MarketingOptions { BlogBaseUrl = "http://blog.test" }));

        var stories = await blog.ListAsync(default);
        var draft = await blog.DraftAsync(
            new StoryDraftInput(stories[0].Link, "nimcha", [ChannelType.Telegram], LocaleType.Uz, "t02-bone"),
            default);
        var again = await blog.ListAsync(default);

        stories[0].Link.Should().Be("http://blog.test/journal/let-one-piece-lead/");
        draft.Caption.Should().Contain("O‘qish: http://blog.test/journal/let-one-piece-lead/");
        again[0].DraftId.Should().Be(draft.Id);
    }

    private (
        Stores Stores,
        LocalAssetService Assets,
        MarketingService Service,
        AutomationService Automation) Services(OcharoMarketingDbContext db)
    {
        var stores = new Stores(db);
        var assets = new LocalAssetService(
            stores.Assets,
            stores.Posts,
            new LocalFileBlobRepository(blobRoot),
            Options.Create(new MarketingOptions()));
        var cards = new Presets();
        var service = stores.Marketing(assets, cards);
        return (stores, assets, service, stores.Automate(service, cards));
    }

    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(
            JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            Encoding.UTF8,
            "application/json"),
    };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(reply(request));
    }

    private sealed class Presets : ICardRenderingService
    {
        public IReadOnlyList<CardPreset> GetPresets() =>
            [new("t02-bone", "Bone studio", "T02", "bone", "", false, 1080, 1350)];
        public CardPreview Compose(CardCompositionInput input) => throw new NotSupportedException();
        public Task<byte[]> RenderPngAsync(string html, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<byte[]> RenderAtlasPdfAsync(
            IReadOnlyList<CardAtlasItem> items,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
