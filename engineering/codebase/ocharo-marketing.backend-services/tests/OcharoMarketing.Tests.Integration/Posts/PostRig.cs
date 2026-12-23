using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Deliveries;
using OcharoMarketing.Domain.Deliveries.Entities;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Posts;

/// <summary>Holds a database with one listed product and its image, and the real post services over it.</summary>
public sealed class PostRig : IAsyncLifetime
{
    /// <summary>The instant the services read.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A one-pixel PNG.</summary>
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aCfoAAAAASUVORK5CYII=");

    /// <summary>One preset, and no drawing.</summary>
    public static readonly ICardRenderingService Cards = new Presets();

    private readonly MarketingDatabase database = new();

    /// <summary>Gets the clock.</summary>
    public FakeTimeProvider Clock { get; } = new(Now);

    /// <summary>Gets the local blob folder.</summary>
    public string BlobRoot { get; } = Path.Combine(
        Path.GetTempPath(), "ocharo-post-tests", Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await database.InitializeAsync();
        await using var db = NewContext();
        await Assets(db).SaveAsync(Png, "front.png", "Test front", "front", default, "front");
        await new MarketingRepository(db).SeedAsync(
            new BrandModel("Ocharo", "Asia/Tashkent", null), [Product("nimcha", "Nimcha vest")], default);
    }

    public async Task DisposeAsync()
    {
        await database.DisposeAsync();
        if (Directory.Exists(BlobRoot)) Directory.Delete(BlobRoot, true);
    }

    public OcharoMarketingDbContext NewContext() => database.NewContext();

    public LocalFileBlobRepository Blobs() => new(BlobRoot);

    public LocalAssetService Assets(OcharoMarketingDbContext db) => new(
        new AssetRepository(db), new PostRepository(db), Blobs(), Options.Create(new MarketingOptions()));

    public MarketingService Service(OcharoMarketingDbContext db) => new(
        new PostRepository(db),
        new ProductRepository(db),
        new AssetRepository(db),
        Assets(db),
        Cards,
        Clock);

    /// <summary>A post of the listed product on Telegram.</summary>
    public static DraftInput Input() =>
        new("Nimcha", "nimcha", "t02-bone", LocaleType.En, "Caption", [ChannelType.Telegram]);

    public static ProductModel Product(string id, string name) =>
        new(id, name, "Vest", "", "", "front", ["front"], [], null, "UZS", "review", "test", []);

    /// <summary>A page of a list, counted from one as a request counts it.</summary>
    public static IndexedPaginationModel Page(int number, int size) =>
        IndexedPaginationModel.Resolve(new PageApiRequest { PageNumber = number, PageSize = size }, size);

    /// <summary>Saves and approves a post.</summary>
    public async Task<DraftModel> ApprovedAsync(DraftInput? input = null)
    {
        await using var db = NewContext();
        var draft = await Service(db).SaveDraftAsync(null, input ?? Input(), default);
        return await Service(db).ApproveAsync(draft.Id, 1, default);
    }

    /// <summary>Plans an approved post on its first channel.</summary>
    public async Task<ScheduleModel> PlannedAsync(DraftModel draft, DateTimeOffset at)
    {
        await using var db = NewContext();
        return await Service(db).ScheduleAsync(
            draft.Id, new ScheduleInput(draft.Revision, draft.Channels[0], at), default);
    }

    /// <summary>Queues a plan the way the delivery side does: the plan's row first, then its delivery's.</summary>
    /// <param name="db">The context, whose transaction the writes take part in.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="draft">The plan's draft.</param>
    /// <param name="status">The delivery's status.</param>
    public static async Task QueueAsync(
        OcharoMarketingDbContext db,
        ScheduleModel plan,
        DraftModel draft,
        PublicationStatus status = PublicationStatus.Queued)
    {
        var row = await db.Schedules.FindAsync(plan.Id);
        row!.Status = status.ToScheduleStatus();
        row.Json = MarketingJson.Write(plan with { Status = row.Status });
        await db.SaveChangesAsync();
        var provider = plan.Channel.ToText();
        var identity = new DeliveryIdentityModel(provider, provider, 1, "account", "account", "Account", ["text"], Now);
        var receipt = status == PublicationStatus.Published ? new ProviderReceipt(provider, "published", "post") : null;
        var operation = new PublicationOperationModel(
            "operation-" + plan.Id, plan.Id, provider, provider, 1, status, "authorized", plan.ScheduledAt, Now, null,
            Now, "Queued", receipt, new PublicationSnapshotModel(draft, identity, []));
        db.PublicationOperations.Add(new PublicationOperationRecord
        {
            Id = operation.Id,
            ScheduleId = plan.Id,
            Provider = provider,
            ConnectionId = provider,
            ConnectionRevision = 1,
            Status = status,
            DueAt = plan.ScheduledAt.ToUnixTimeMilliseconds(),
            Json = MarketingJson.Write(operation),
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Withdraws a product, as a feed that stopped listing it does.</summary>
    public async Task WithdrawAsync(string id, string name)
    {
        await using var db = NewContext();
        var products = new ProductRepository(db);
        await products.UpsertProductAsync(Product(id, name), ProductSourceType.Catalogue, default);
        await products.WithdrawAbsentAsync(ProductSourceType.Catalogue, [], Now.AddDays(-1), default);
    }

    private sealed class Presets : ICardRenderingService
    {
        public IReadOnlyList<CardPreset> GetPresets() =>
            [new("t02-bone", "Bone studio", "T02", "bone", "", false, 1080, 1350)];

        public CardPreview Compose(CardCompositionInput input) => new("<html></html>", []);

        public Task<byte[]> RenderPngAsync(string html, CancellationToken ct) => throw new NotSupportedException();

        public Task<byte[]> RenderAtlasPdfAsync(IReadOnlyList<CardAtlasItem> items, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
