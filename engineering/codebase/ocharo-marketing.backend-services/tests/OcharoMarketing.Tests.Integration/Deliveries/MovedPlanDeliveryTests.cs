using AwesomeAssertions;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A plan moved to another time goes out then, once, as if it was queued afresh.</summary>
public sealed class MovedPlanDeliveryTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Queue_ShouldRefuse_WhenThePlanMovedWhileItWasPrepared()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.PlanAsync(db);
        await harness.Service(db).VerifyAsync("telegram", default);
        // Queueing reads the photo between reading the plan and saving; a colleague moves the plan then.
        harness.Assets.Script.Enqueue(_ => MoveAsync(plan, TimeSpan.FromDays(2)));
        await using var queueing = harness.Database.NewContext();

        var refused = await FluentActions.Awaiting(() => harness.QueueAsync(queueing, plan))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(409);
        refused.Which.Error.Metadata![MarketingErrors.ReasonKey].Should().Be(ConflictReasonConstants.ScheduleChanged);
        harness.Clock.Advance(TimeSpan.FromMinutes(2));
        await ProcessAsync();
        harness.Telegram.Requests.Should().BeEmpty();
        (await DeliveryHarness.Deliveries(db).FindOperationAsync(plan.Id, default)).Should().BeNull();
    }

    [Fact]
    public async Task Move_ShouldDropTheOldUpload_SoTheNewTimeSendsAFreshOneOnce()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db, ChannelType.X);
        var uploaded = new ProviderReceipt("x", "media_uploaded", "555");
        harness.X.Script.Enqueue((_, _) => Task.FromResult(new SocialPublishResult(
            BrokerOutcome.Unavailable, "x", "http_429", "Wait.", uploaded)));
        await ProcessAsync();
        (await harness.OperationAsync(plan.Id)).Receipt.Should().NotBeNull();

        await MoveAsync(plan, TimeSpan.FromDays(3));

        var moved = await harness.OperationAsync(plan.Id);
        moved.Receipt.Should().BeNull();
        moved.Phase.Should().Be("authorized");
        moved.Message.Should().NotContain("tried again");
        harness.Clock.Advance(TimeSpan.FromMinutes(30));
        await ProcessAsync();
        harness.X.Requests.Should().HaveCount(1, "the post waits for its new time");
        harness.Clock.Advance(TimeSpan.FromDays(3));
        await ProcessAsync();
        await ProcessAsync();
        harness.X.Requests.Should().HaveCount(2);
        harness.X.Requests[1].ResumeReceipt.Should().BeNull();
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
    }

    [Fact]
    public async Task Move_ShouldGiveThePostAllItsAttemptsAgain()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        for (var attempt = 1; attempt < harness.Publication.CurrentValue.MaximumAttempts; attempt++)
        {
            harness.Telegram.Answer(BrokerOutcome.Unavailable, "Unreachable.");
            await ProcessAsync();
            harness.Clock.Advance(TimeSpan.FromMinutes(31));
        }
        await MoveAsync(plan, TimeSpan.FromDays(1));
        harness.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        harness.Telegram.Answer(BrokerOutcome.Unavailable, "Unreachable.");

        await ProcessAsync();

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Queued);
    }

    [Fact]
    public async Task Cancel_ShouldRefuseAMovedQueuedPlan_ThenAnswerItsRepeats()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.PlanAsync(db);
        await harness.QueueAsync(db, plan);
        await MoveAsync(plan, TimeSpan.FromDays(2));
        var deliveries = DeliveryHarness.Deliveries(db);
        var now = harness.Clock.GetUtcNow();

        var refused = await FluentActions
            .Awaiting(() => deliveries.CancelAsync(plan.Id, plan.ScheduledAt, now, default))
            .Should().ThrowExactlyAsync<AppException>();
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Queued);
        var cancelled = await deliveries.CancelAsync(plan.Id, now.AddDays(2), now, default);
        var again = await deliveries.CancelAsync(plan.Id, plan.ScheduledAt, now, default);

        refused.Which.Error.Metadata![MarketingErrors.ScheduledAtKey].Should().Be(now.AddDays(2));
        cancelled.Status.Should().Be(ScheduleStatus.Cancelled);
        again.Should().Be(cancelled);
    }

    private async Task MoveAsync(ScheduleModel plan, TimeSpan ahead)
    {
        await using var db = harness.Database.NewContext();
        var now = harness.Clock.GetUtcNow();
        await new PostRepository(db).MoveScheduleAsync(plan.Id, plan.ScheduledAt, now + ahead, now, default);
    }

    private async Task ProcessAsync()
    {
        await using var db = harness.Database.NewContext();
        await harness.Service(db).ProcessNextAsync(default);
    }
}
