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
using OcharoMarketing.Infrastructure.Operations.Services;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>Unattended passes: due checks, error recording and plans-only behaviour.</summary>
public sealed class AutomationRunnerTests : IAsyncLifetime
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aCfoAAAAASUVORK5CYII=");
    private readonly MarketingDatabase database = new();
    private readonly string blobRoot = Path.Combine(
        Path.GetTempPath(),
        "ocharo-runner-tests",
        Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await database.InitializeAsync();
        await using var db = database.NewContext();
        var stores = new Stores(db);
        var assets = new LocalAssetService(
            stores.Assets,
            stores.Posts,
            new LocalFileBlobRepository(blobRoot),
            Options.Create(new MarketingOptions()));
        await assets.SaveAsync(Png, "front.png", "Test front", "front", default, "front");
        await stores.Workspace.SeedAsync(new BrandModel("OCHARO", "Asia/Tashkent", null),
            [
                new ProductModel(
                    "nimcha",
                    "Nimcha",
                    "nimcha",
                    "",
                    "",
                    "front",
                    ["front"],
                    [],
                    null,
                    "UZS",
                    "review",
                    "test",
                    [])],
            default);
    }

    public async Task DisposeAsync()
    {
        await database.DisposeAsync();
        if (Directory.Exists(blobRoot)) Directory.Delete(blobRoot, true);
    }

    [Fact]
    public async Task RunDue_ShouldRunNothingUntilEnabledThenRecordFailuresAndStillPlan()
    {
        await using var db = database.NewContext();
        var stores = new Stores(db);
        var assets = new LocalAssetService(
            stores.Assets,
            stores.Posts,
            new LocalFileBlobRepository(blobRoot),
            Options.Create(new MarketingOptions()));
        var service = stores.Marketing(assets, new NoCards());
        var automation = stores.Automate(service, new NoCards());
        var offline = new HttpClient(new Offline());
        var runner = new AutomationRunner(
            new CatalogueSyncService(
                stores.Products,
                stores.Assets,
                assets,
                offline,
                Options.Create(new MarketingOptions { CatalogueBaseUrl = "http://offline.test" })),
            automation, stores.Automation, TimeProvider.System, new WorkerHealthService(TimeProvider.System),
            NullLogger<AutomationRunner>.Instance, MarketingPostgres.NoStore());
        var draft = await service.SaveDraftAsync(
            null,
            new DraftInput("Nimcha", "nimcha", "t02-bone", LocaleType.Uz, "Caption", [ChannelType.Telegram]),
            default);
        await service.ApproveAsync(draft.Id, draft.Revision, default);

        var idle = await runner.RunDueAsync(default);
        await automation.SaveAsync(AutomationService.Default() with
        {
            Slots = [new PostingSlotModel("", ChannelType.Telegram, [1, 2, 3, 4, 5, 6, 7], "09:00", true)],
            AutoSyncHours = 6,
            AutoFillDays = 7,
        }, default);
        await runner.RunDueAsync(default);
        var status = await runner.StatusAsync(default);
        var schedules = await stores.Posts.GetSchedulesAsync(default);

        idle.Should().BeFalse();
        status.LastError.Should().Contain("Ocharo Catalogue");
        status.LastSyncAt.Should().NotBeNull();
        status.LastFillPlanned.Should().Be(1);
        schedules.Should().AllSatisfy(s => s.Status.Should().Be(ScheduleStatus.Planned));
    }

    private sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new HttpRequestException("offline");
    }

    private sealed class NoCards : ICardRenderingService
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
