using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Operations.Services;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Persistence;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Automation;
using WoD.Sdk.Beta.Be.Storage.FileSystem;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>Marketing's automation over a database of its own and a stand-in catalogue.</summary>
internal sealed class AutomationHarness : IAsyncDisposable
{
    /// <summary>A preset the harness's cards know.</summary>
    public const string Preset = "t02-bone";

    /// <summary>The seeded product, which no feed lists.</summary>
    public const string Seed = "seeded";

    private static readonly byte[] Png = [137, 80, 78, 71, 13, 10, 26, 10];

    private readonly MarketingDatabase _database = new();
    private readonly string _blobs = Path.Combine(
        Path.GetTempPath(), "ocharo-automation-harness", Guid.NewGuid().ToString("N"));

    /// <summary>Gets the catalogue every pass reads.</summary>
    public CatalogueStub Catalogue { get; } = new();

    /// <summary>Creates the harness with a brand and one seeded product.</summary>
    public static async Task<AutomationHarness> CreateAsync()
    {
        var harness = new AutomationHarness();
        await harness._database.InitializeAsync();
        await using var pass = harness.NewPass();
        await pass.Assets.SaveAsync(Png, "front.png", "Test front", "front", default, "seed-front");
        await pass.Stores.Workspace.SeedAsync(
            new BrandModel("OCHARO", "Asia/Tashkent", null), [Product(Seed)], default);
        return harness;
    }

    /// <summary>Starts a pass as the host does: every service over a context of its own.</summary>
    public Pass NewPass(MarketingOptions? options = null, params IInterceptor[] interceptors) => new(
        _database.NewContext(interceptors),
        _blobs,
        new HttpClient(Catalogue, disposeHandler: false),
        options ?? new MarketingOptions { CatalogueBaseUrl = CatalogueStub.Origin });

    public async ValueTask DisposeAsync()
    {
        Catalogue.Dispose();
        await _database.DisposeAsync();
        if (Directory.Exists(_blobs)) Directory.Delete(_blobs, true);
    }

    private static ProductModel Product(string id) => new(
        id, "Nimcha", "nimcha", "Atlas", "", "seed-front", ["seed-front"], ["S"], null, "UZS", "review", "test", []);

    /// <summary>The services of one pass or request.</summary>
    internal sealed class Pass : IAsyncDisposable
    {
        public Pass(OcharoMarketingDbContext db, string blobs, HttpClient http, MarketingOptions options)
        {
            Db = db;
            Stores = new Stores(db);
            Assets = new LocalAssetService(
                Stores.Assets, Stores.Posts, new LocalFileBlobRepository(blobs), Options.Create(options));
            Marketing = Stores.Marketing(Assets, new Cards());
            Automation = Stores.Automate(Marketing, new Cards());
            Sync = new CatalogueSyncService(Stores.Products, Stores.Assets, Assets, http, Options.Create(options));
            Runner = new AutomationRunner(
                Sync,
                Automation,
                Stores.Automation,
                TimeProvider.System,
                new WorkerHealthService(TimeProvider.System),
                NullLogger<AutomationRunner>.Instance,
                MarketingPostgres.NoStore());
        }

        public OcharoMarketingDbContext Db { get; }
        public Stores Stores { get; }
        public LocalAssetService Assets { get; }
        public MarketingService Marketing { get; }
        public AutomationService Automation { get; }
        public CatalogueSyncService Sync { get; }
        public AutomationRunner Runner { get; }

        /// <summary>Saves the default settings with a change.</summary>
        public Task<AutomationSettingsModel> SetAsync(Func<AutomationSettingsModel, AutomationSettingsModel> change) =>
            Automation.SaveAsync(change(AutomationService.Default()), default);

        /// <summary>Fills two weeks of slots and reads what it did.</summary>
        public async Task<SlotFillReport> FillAsync() =>
            await Automation.ReportAsync(await Automation.FillAsync(14, default), default);

        /// <summary>Saves and approves a Telegram draft.</summary>
        public async Task<DraftModel> ApprovedDraftAsync(string title, string productId = Seed)
        {
            var draft = await Marketing.SaveDraftAsync(
                null,
                new DraftInput(title, productId, Preset, LocaleType.Uz, "Caption", [ChannelType.Telegram]),
                default);
            return await Marketing.ApproveAsync(draft.Id, draft.Revision, default);
        }

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private sealed class Cards : ICardRenderingService
    {
        public IReadOnlyList<CardPreset> GetPresets() =>
            [new(Preset, "Bone studio", "T02", "bone", "", false, 1080, 1350)];

        public CardPreview Compose(CardCompositionInput input) => throw new NotSupportedException();

        public Task<byte[]> RenderPngAsync(string html, CancellationToken ct) => throw new NotSupportedException();

        public Task<byte[]> RenderAtlasPdfAsync(IReadOnlyList<CardAtlasItem> items, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
