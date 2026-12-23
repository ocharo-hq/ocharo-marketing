using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Operations.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Deliveries.Entities;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Operations.Services;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Infrastructure.Providers;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Automation.Repositories;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence.Deliveries.Repositories;
using OcharoMarketing.Persistence.Operations.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Operations;

/// <summary>Covers concurrent strategy editors, manual observations and the monitor's counts.</summary>
public sealed class OperationsTests : IAsyncLifetime
{
    private readonly MarketingDatabase database = new();
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly string blobs = Path.Combine(
        Path.GetTempPath(),
        "ocharo-operations-tests",
        Guid.NewGuid().ToString("N"));
    public Task InitializeAsync() => database.InitializeAsync();
    public async Task DisposeAsync()
    {
        await database.DisposeAsync();
        if (Directory.Exists(blobs)) Directory.Delete(blobs, true);
    }

    [Fact]
    public async Task SaveChannel_ShouldKeepDefaultsInactiveAndTheWinner_WhenASaveIsStale()
    {
        await using var first = database.NewContext(); await using var second = database.NewContext();
        var initial = await Service(first).ChannelsAsync(default);
        initial.Length.Should().Be(8);
        initial.Should().AllSatisfy(x => { x.Active.Should().BeFalse(); x.WeeklyTarget.Should().Be(0); });
        var input = initial.Single(
            x =>
                x.Channel == ChannelType.Instagram) with
                {
                    Active = true,
                    Audience = "International buyers",
                    Purpose = "Recognition",
                    Pillars = "Fabric stories",
                    Owner = "Designer",
                    WeeklyTarget = 3
                };
        var saved = await Service(first).SaveChannelAsync(ChannelType.Instagram, input, default);
        saved.Revision.Should().Be(1);
        var error = (
            await FluentActions
                .Awaiting(
                    () => Service(second).SaveChannelAsync(
                        ChannelType.Instagram, input with { Purpose = "Lost edit" }, default))
                .Should()
                .ThrowExactlyAsync<AppException>()).Which;
        ErrorStatus.Of(error).Should().Be(409);
        ((await Service(second).ChannelsAsync(default)).Single(x => x.Channel == ChannelType.Instagram).Purpose)
            .Should()
            .Be("Recognition");
        (await second.PublicationOperations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task CompareExchange_ShouldSerializeTwoInitialCreatorsWithoutOverwrite()
    {
        await using var first = database.NewContext(); await using var second = database.NewContext();
        // Operations documents are JSON, as jsonb holds them.
        const string First = """{"by":"first"}""", Second = """{"by":"second"}""", Stale = """{"by":"stale"}""";
        const string Key = "channel:race";
        (await new OperationsRepository(first).CompareExchangeAsync(Key, null, First, default)).Should().BeTrue();
        (await new OperationsRepository(second).CompareExchangeAsync(Key, null, Second, default)).Should().BeFalse();
        (await new OperationsRepository(second).CompareExchangeAsync(Key, Stale, Second, default)).Should().BeFalse();
        var stored = await new OperationsRepository(first).ReadAsync("channel:race", default);
        (JsonDocument.Parse(stored!).RootElement.GetProperty("by").GetString()).Should().Be("first");
    }

    [Fact]
    public async Task Record_ShouldStoreDurableIdempotentSnapshotsWithoutChangingDeliveryStatus()
    {
        await using var first = database.NewContext();
        var input = Observation();
        var saved = await Service(first).RecordAsync(input, "reviewer", default);
        saved.Source.Should().Be("manual"); saved.EngagementRate.Should().Be(10m);
        await using var reopened = database.NewContext();
        var retry = await Service(
            reopened).RecordAsync(input with { Id = input.Id.ToUpperInvariant() }, "another-reviewer", default);
        retry.Should().Be(saved); (await Service(reopened).ObservationsAsync(default)).Should().ContainSingle();
        (await reopened.PublicationOperations.CountAsync()).Should().Be(0);
        (await new PostRepository(reopened).GetSchedulesAsync(default)).Should().BeEmpty();
        (
            ErrorStatus
                .Of(
                    (
                        await FluentActions
                            .Awaiting(
                                () => Service(reopened).RecordAsync(input with { Reach = 50 }, "reviewer", default))
                            .Should()
                            .ThrowExactlyAsync<AppException>()).Which))
                .Should()
                .Be(409);
    }

    [Fact]
    public async Task Record_ShouldKeepRatesUnknownAndSaveARealZero_WhenCountsAreMissing()
    {
        await using var db = database.NewContext();
        var saved = await Service(db).RecordAsync(Observation() with { Likes = null, Views = 0 }, "reviewer", default);
        saved.EngagementRate.Should().BeNull();
        saved.Observation.Views.Should().Be(0);
        saved.Observation.Likes.Should().BeNull();
    }

    [Theory]
    [
        InlineData(
            "negative")][
                InlineData(
                    "future")][
                        InlineData(
                            "before")][
                                InlineData(
                                    "javascript")][
                                        InlineData("credentials")][InlineData("empty")][InlineData("foreign-schedule")]
    public async Task Record_ShouldWriteNothing_WhenTheObservationIsInvalidOrUnbound(string invalid)
    {
        await using var db = database.NewContext();
        var input = Observation();
        input = invalid switch {
            "negative" => input with { Likes = -1 },
            "future" => input with { ObservedAt = clock.GetUtcNow().AddHours(1) },
            "before" => input with { ObservedAt = input.PublishedAt.AddMinutes(-1) },
            "javascript" => input with { PostUrl = "javascript:alert(1)" },
            "credentials" => input with { PostUrl = "https://user:secret@example.test/post" },
            "empty" =>
                input with { Views = null, Reach = null, Likes = null, Comments = null, Shares = null, Saves = null },
            _ => input with { ScheduleId = "foreign" } };
        (
            ErrorStatus
                .Of(
                    (
                        await FluentActions
                            .Awaiting(() => Service(db).RecordAsync(input, "reviewer", default))
                            .Should()
                            .ThrowExactlyAsync<AppException>()).Which))
                .Should()
                .Be(400);
        (await Service(db).ObservationsAsync(default)).Should().BeEmpty();
    }

    [Fact]
    public async Task Overview_ShouldDeduplicateSnapshotsUseTheTashkentWeekAndKeepPlansApart()
    {
        await using var db = database.NewContext(); var service = Service(db);
        var input = Observation(); await service.RecordAsync(input, "reviewer", default);
        await service.RecordAsync(
            input with { Id = Guid.NewGuid().ToString(), ObservedAt = clock.GetUtcNow(), Reach = 200 },
            "reviewer", default);
        var repository = new PostRepository(db);
        var draft = new DraftModel("draft", "Planned only", "product", "t02-bone", LocaleType.En, "Caption",
            [ChannelType.Instagram], [], 1, 1, DraftStatus.Approved, clock.GetUtcNow(), clock.GetUtcNow());
        await repository.SaveDraftAsync(draft, null, default);
        await repository.ApproveDraftAsync(draft.Id, 1, default);
        await repository.ScheduleAsync(
            new("plan", "draft", 1, ChannelType.Instagram, clock.GetUtcNow().AddHours(-2), ScheduleStatus.Planned, null,
                null, draft.Title),
            default);
        var overview = await service.OverviewAsync(default);
        var instagram = overview.Channels.Single(x => x.Strategy.Channel == ChannelType.Instagram);
        instagram.ManualPostsThisWeek.Should().Be(1); instagram.ConfirmedReceiptsThisWeek.Should().Be(0);
        instagram.DuePlans.Should().Be(1); overview.Observations.Length.Should().Be(2);
        overview.WeekStartsAt.Should().Be(new DateTimeOffset(2026, 9, 27, 19, 0, 0, TimeSpan.Zero));
        overview.Workers.Should().AllSatisfy(x => x.Status.Should().Be("unobserved"));
        overview.Delivery.PublishingEnabled.Should().BeFalse(); overview.Delivery.MetricReadsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Overview_ShouldCountTheConfirmationDate_WhenAReceiptIsReconciledAcrossWeeks()
    {
        await using var db = database.NewContext(); var service = Service(db);
        var lastWeek = clock.GetUtcNow().AddDays(-8);
        var draft = new DraftModel(
            "old-draft",
            "Old post",
            "p",
            "t02-bone",
            LocaleType.En,
            "Caption",
            [ChannelType.X],
            [],
            1,
            1,
            DraftStatus.Approved,
            lastWeek,
            lastWeek);
        var snapshot = new PublicationSnapshotModel(
            draft,
            new("x", "x", 1, "account", "account", "Account", ["public-metrics"], lastWeek),
            []);
        var operation = new PublicationOperationModel(
            "old-op",
            "old-schedule",
            "x",
            "x",
            1,
            PublicationStatus.Published,
            "complete",
            lastWeek,
            lastWeek, lastWeek, clock.GetUtcNow(), "Receipt reconciled today", new("x", "published", "old-post"),
            snapshot);
        db.PublicationOperations.Add(
            new PublicationOperationRecord
            {
                Id=operation.Id,
                ScheduleId=operation.ScheduleId,
                Provider="x",
                ConnectionId="x",
                Status=PublicationStatus.Published,
                Json=MarketingJson.Write(operation)
            });
        await db.SaveChangesAsync();
        var overview = await service.OverviewAsync(default);
        (overview.Channels.Single(x => x.Strategy.Channel == ChannelType.X).ConfirmedReceiptsThisWeek).Should().Be(1);
        (overview.Channels.Single(x => x.Strategy.Channel == ChannelType.X).ManualPostsThisWeek).Should().Be(0);
        // DTO and UI explicitly call this confirmations; no derived publication date exists for this receipt.
        MarketingJson.Write(overview).Should().NotContain("publishedThisWeek");
    }

    [Fact]
    public async Task Overview_ShouldWarnOfNoSlotDeficit_WhenAChannelIsManualOnly()
    {
        await using var db = database.NewContext(); var service = Service(db);
        var whatsapp = (await service.ChannelsAsync(default)).Single(x => x.Channel == ChannelType.Whatsapp);
        await service.SaveChannelAsync(
            ChannelType.Whatsapp,
            whatsapp with { Active = true, WeeklyTarget = 2, Owner = "Operator" },
            default);
        var result = (await service.OverviewAsync(default)).Channels
            .Single(x => x.Strategy.Channel == ChannelType.Whatsapp);
        result.Warnings.Should().NotContain(x => x.Contains("slot count"));
    }

    [Fact]
    public void WorkerHealth_ShouldStayUnobservedUntilChecksAndTurnStale_WhenChecksStop()
    {
        var health = new WorkerHealthService(clock);
        health.Read().Should().AllSatisfy(x => x.Status.Should().Be("unobserved"));
        health.Started("automation"); health.Completed("automation");
        (health.Read().Single(x => x.Worker == "automation").Status).Should().Be("healthy");
        clock.Advance(TimeSpan.FromMinutes(12));
        (health.Read().Single(x => x.Worker == "automation").Status).Should().Be("stale");
        health.Failed("automation"); (health.Read().Single(x => x.Worker == "automation").Status).Should().Be("failed");
        health.Completed("automation");
        (health.Read().Single(x => x.Worker == "automation").LastError).Should().BeNull();
    }

    private EngagementInput Observation() =>
        new(Guid.NewGuid().ToString(), ChannelType.Instagram, "https://example.test/posts/one", "Synthetic post", null,
        clock.GetUtcNow().AddHours(-2), clock.GetUtcNow().AddHours(-1), 500, 100, 4, 2, 1, 3, null, null, null,
        "Synthetic manual Insights evidence");

    private OperationsService Service(OcharoMarketingDbContext db)
    {
        var posts = new PostRepository(db);
        var products = new ProductRepository(db);
        var storedAssets = new AssetRepository(db);
        var settings = new AutomationRepository(db);
        var assets = new LocalAssetService(
            storedAssets,
            posts,
            new LocalFileBlobRepository(blobs),
            Options.Create(new MarketingOptions()));
        var marketing = new MarketingService(
            posts, products, storedAssets, assets, new Cards(), clock);
        var automation = new AutomationService(
            settings, posts, products, new MarketingRepository(db), marketing, new Cards(), clock);
        var catalogue = new CatalogueSyncService(
            products,
            storedAssets,
            assets,
            new HttpClient(new NeverHttp()),
            Options.Create(new MarketingOptions()));
        return new(new OperationsRepository(db), posts, new DeliveryRepository(db, posts), automation,
            new AutomationRunner(catalogue, automation, settings, clock, new WorkerHealthService(clock),
                NullLogger<AutomationRunner>.Instance, MarketingPostgres.NoStore()),
            TestDeliveryPolicy.Create(new ConfigurationBuilder().Build(), new TelegramProviderOptions(),
                new XProviderOptions()),
            new WorkerHealthService(clock), clock);
    }

    private sealed class NeverHttp : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new InvalidOperationException("Operations may not contact providers.");
    }
    private sealed class Cards : ICardRenderingService {
        public IReadOnlyList<CardPreset> GetPresets() =>
            [new("t02-bone", "Bone", "T02", "bone", "", false, 1080, 1350)];
        public CardPreview Compose(CardCompositionInput input) => throw new NotSupportedException();
        public Task<byte[]> RenderPngAsync(string html, CancellationToken ct) => throw new NotSupportedException();
        public Task<byte[]> RenderAtlasPdfAsync(IReadOnlyList<CardAtlasItem> items, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
