using AwesomeAssertions;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Support.Core;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A worker acts on a delivery as it stands under its plan's lock, never as it read it before.</summary>
public sealed class StaleReadTests : IAsyncLifetime
{
    /// <summary>How often a move and a worker's pass start together.</summary>
    private const int Rounds = 300;

    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Claim_ShouldSendNothing_WhenThePlanMovedSinceTheWorkerReadIt()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        var tomorrow = harness.Clock.GetUtcNow().AddDays(1);

        await ProcessAsync(beforeTheLock: () => MoveAsync(plan, tomorrow));

        harness.Telegram.Requests.Should().BeEmpty();
        var waiting = await harness.OperationAsync(plan.Id);
        waiting.Status.Should().Be(PublicationStatus.Queued);
        waiting.DueAt.Should().BeCloseTo(tomorrow, TimeSpan.FromMilliseconds(1));
        (await harness.ScheduleAsync(plan.Id)).Status.Should().Be(ScheduleStatus.Queued);
        harness.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        await ProcessAsync();
        harness.Telegram.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task Claim_ShouldKeepTheWaitAndTheUpload_WhenAnotherHostJustGotThem()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db, ChannelType.X);
        var uploaded = new ProviderReceipt("x", "media_uploaded", "555");
        harness.X.Script.Enqueue((_, _) => Task.FromResult(new SocialPublishResult(
            BrokerOutcome.Unavailable, "x", "http_429", "Wait.", uploaded, TimeSpan.FromMinutes(20))));

        await ProcessAsync(beforeTheLock: () => ProcessAsync());

        harness.X.Requests.Should().ContainSingle();
        var waiting = await harness.OperationAsync(plan.Id);
        waiting.Status.Should().Be(PublicationStatus.Queued);
        waiting.NextAttemptAt.Should().Be(harness.Clock.GetUtcNow().AddMinutes(20));
        waiting.Receipt!.ExternalId.Should().Be("555");
    }

    [Fact]
    public async Task Claim_ShouldNeverSendAMovedPost_WhenTheMoveAndThePassStartTogether()
    {
        await using var db = harness.Database.NewContext();
        var wrong = new List<string>();
        for (var round = 0; round < Rounds; round++)
        {
            var plan = await harness.DueAsync(db);
            var sent = harness.Telegram.Requests.Count;

            var move = TryMoveAsync(plan, harness.Clock.GetUtcNow().AddDays(30));
            await Task.WhenAll(move, ProcessAsync());

            var isSent = harness.Telegram.Requests.Count > sent;
            if (isSent == await move) wrong.Add($"round {round}: moved {await move}, sent {isSent}");
        }

        wrong.Should().BeEmpty();
    }

    [Fact]
    public async Task Hold_ShouldKeepTheNewTime_WhenThePlanMovedSinceItWasRead()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.PlanAsync(db);
        await harness.QueueAsync(db, plan);
        var tomorrow = harness.Clock.GetUtcNow().AddDays(1);
        await using var holding = harness.Database.NewContext(
            new BeforeCommandInterceptor("FOR UPDATE", () => MoveAsync(plan, tomorrow)));

        await DeliveryHarness.Deliveries(holding).HoldQueuedAsync(
            "telegram", "The channel is off.", harness.Clock.GetUtcNow(), default);

        var held = await harness.OperationAsync(plan.Id);
        held.Status.Should().Be(PublicationStatus.Held);
        held.DueAt.Should().BeCloseTo(tomorrow, TimeSpan.FromMilliseconds(1));
        (await harness.ScheduleAsync(plan.Id)).Status.Should().Be(ScheduleStatus.Planned);
    }

    [Fact]
    public async Task Hold_ShouldLeaveAPost_WhenAnotherWorkerClaimedItMeanwhile()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        await using var claiming = harness.Database.NewContext();
        await using var holding = harness.Database.NewContext(
            new BeforeCommandInterceptor("FOR UPDATE", async () => await DeliveryHarness.Deliveries(claiming)
                .ClaimDueAsync(harness.Clock.GetUtcNow(), TimeSpan.FromMinutes(10), default)));

        await DeliveryHarness.Deliveries(holding).HoldQueuedAsync(
            null, "Publishing is off.", harness.Clock.GetUtcNow(), default);

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Running);
    }

    [Fact]
    public async Task Recover_ShouldKeepAReceipt_WhenItWasSavedSinceTheRead()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db, ChannelType.X);
        var behind = harness.Clock.GetUtcNow();
        await using var slower = harness.Database.NewContext();
        var worker = DeliveryHarness.Deliveries(slower);
        var claim = await worker.ClaimDueAsync(behind, TimeSpan.FromMinutes(10), default);
        await worker.MarkDispatchAsync(claim!, behind, default);
        var receipt = new ProviderReceipt("x", "published", "9001");
        await using var faster = harness.Database.NewContext(new BeforeCommandInterceptor(
            "FOR UPDATE", () => worker.CheckpointAsync(claim!, receipt, behind, default)));

        await DeliveryHarness.Deliveries(faster).RecoverExpiredAsync(behind.AddMinutes(11), default);

        var recovered = await harness.OperationAsync(plan.Id);
        recovered.Status.Should().Be(PublicationStatus.Unknown);
        recovered.Receipt!.ExternalId.Should().Be("9001");
    }

    private async Task MoveAsync(ScheduleModel plan, DateTimeOffset to)
    {
        await using var db = harness.Database.NewContext();
        await new PostRepository(db).MoveScheduleAsync(
            plan.Id, plan.ScheduledAt, to, harness.Clock.GetUtcNow(), default);
    }

    /// <summary>Moves a plan; false when its delivery had begun.</summary>
    private async Task<bool> TryMoveAsync(ScheduleModel plan, DateTimeOffset to)
    {
        try
        {
            await MoveAsync(plan, to);
            return true;
        }
        catch (AppException)
        {
            return false;
        }
    }

    /// <summary>Runs one pass of a worker, with something done between its read and its lock.</summary>
    private async Task ProcessAsync(Func<Task>? beforeTheLock = null)
    {
        await using var db = harness.Database.NewContext(
            new BeforeCommandInterceptor("FOR UPDATE", beforeTheLock ?? (() => Task.CompletedTask)));
        await harness.Service(db).ProcessNextAsync(default);
    }
}
