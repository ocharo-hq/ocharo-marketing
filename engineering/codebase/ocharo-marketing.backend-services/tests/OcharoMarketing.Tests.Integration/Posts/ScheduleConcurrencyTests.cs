using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Posts;

/// <summary>A plan's cancel and move against the delivery side, on two connections.</summary>
public sealed class ScheduleConcurrencyTests(PostRig rig) : IClassFixture<PostRig>
{
    private static readonly DateTimeOffset At = PostRig.Now.AddDays(2);
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    [Fact]
    public async Task Cancel_ShouldRefuseAndKeepTheDelivery_WhenTheQueueCommitsFirst()
    {
        var draft = await rig.ApprovedAsync();
        var plan = await rig.PlannedAsync(draft, At);
        await using var queueing = rig.NewContext();
        await using var transaction = await queueing.Database.BeginTransactionAsync();
        await PostRig.QueueAsync(queueing, plan, draft);
        await using var cancelling = rig.NewContext();
        var cancel = new PostRepository(cancelling).CancelScheduleAsync(plan.Id, At, default);
        await Task.Delay(Settle);
        cancel.IsCompleted.Should().BeFalse("the cancel waits for the plan's row");
        await transaction.CommitAsync();

        var refused = (await FluentActions.Awaiting(() => cancel).Should().ThrowExactlyAsync<AppException>()).Which;

        ErrorStatus.Of(refused).Should().Be(409);
        (await StatusesAsync(plan.Id)).Should().Be((ScheduleStatus.Queued, PublicationStatus.Queued));
    }

    [Fact]
    public async Task Cancel_ShouldRefuse_WhenThePlanWasQueuedBefore()
    {
        var draft = await rig.ApprovedAsync();
        var plan = await rig.PlannedAsync(draft, At);
        await using var db = rig.NewContext();
        await PostRig.QueueAsync(db, plan, draft);

        await RefusedAsync(() => new PostRepository(db).CancelScheduleAsync(plan.Id, At, default));

        (await StatusesAsync(plan.Id)).Should().Be((ScheduleStatus.Queued, PublicationStatus.Queued));
    }

    [Fact]
    public async Task Cancel_ShouldAnswerTheSamePlan_WhenRepeated()
    {
        var plan = await rig.PlannedAsync(await rig.ApprovedAsync(), At);
        await using var db = rig.NewContext();
        var posts = new PostRepository(db);

        var first = await posts.CancelScheduleAsync(plan.Id, At, default);
        var second = await posts.CancelScheduleAsync(plan.Id, At, default);

        first.Status.Should().Be(ScheduleStatus.Cancelled);
        second.Should().Be(first);
    }

    [Theory]
    [InlineData(PublicationStatus.Queued, ScheduleStatus.Queued)]
    [InlineData(PublicationStatus.Held, ScheduleStatus.Planned)]
    public async Task Move_ShouldMoveTheDeliveryToo_WhenNothingWasSent(
        PublicationStatus delivery, ScheduleStatus planStatus)
    {
        var draft = await rig.ApprovedAsync();
        var plan = await rig.PlannedAsync(draft, At);
        await using var db = rig.NewContext();
        await PostRig.QueueAsync(db, plan, draft, delivery);
        db.ChangeTracker.Clear();

        var moved = await rig.Service(db).MoveAsync(plan.Id, At, At.AddHours(3), default);

        moved.ScheduledAt.Should().Be(At.AddHours(3));
        moved.Status.Should().Be(planStatus);
        var row = await db.PublicationOperations.AsNoTracking().SingleAsync(x => x.ScheduleId == plan.Id);
        row.DueAt.Should().Be(At.AddHours(3).ToUnixTimeMilliseconds());
        row.Status.Should().Be(delivery);
        MarketingJson.Read<PublicationOperationModel>(row.Json).DueAt.Should().Be(At.AddHours(3));
        (await db.Schedules.AsNoTracking().SingleAsync(x => x.Id == plan.Id)).ScheduledAt
            .Should().Be(At.AddHours(3).ToUnixTimeMilliseconds());
    }

    [Theory]
    [InlineData(PublicationStatus.Running)]
    [InlineData(PublicationStatus.Published)]
    [InlineData(PublicationStatus.Unknown)]
    public async Task Move_ShouldRefuse_WhenTheDeliveryStarted(PublicationStatus status)
    {
        var draft = await rig.ApprovedAsync();
        var plan = await rig.PlannedAsync(draft, At);
        await using var db = rig.NewContext();
        await PostRig.QueueAsync(db, plan, draft, status);

        await RefusedAsync(() => rig.Service(db).MoveAsync(plan.Id, At, At.AddHours(3), default));
    }

    [Fact]
    public async Task Move_ShouldRefuse_WhenTheSlotIsTakenTheTimeIsPastOrThePlanIsCancelled()
    {
        var draft = await rig.ApprovedAsync();
        var plan = await rig.PlannedAsync(draft, At);
        await rig.PlannedAsync(draft, At.AddHours(1));
        await using var db = rig.NewContext();

        await RefusedAsync(() => rig.Service(db).MoveAsync(plan.Id, At, At.AddHours(1), default));
        await RefusedAsync(() => rig.Service(db).MoveAsync(plan.Id, At, PostRig.Now, default), 400);
        await RefusedAsync(() => rig.Service(db).MoveAsync("unknown", At, At, default), 404);
        await new PostRepository(db).CancelScheduleAsync(plan.Id, At, default);
        await RefusedAsync(() => rig.Service(db).MoveAsync(plan.Id, At, At.AddHours(5), default));
    }

    [Fact]
    public async Task Schedule_ShouldPlanOnce_WhenTwoRequestsAskForTheSameSlot()
    {
        var draft = await rig.ApprovedAsync();
        await using var first = rig.NewContext();
        await using var second = rig.NewContext();
        var input = new ScheduleInput(1, draft.Channels[0], At);
        Task<ScheduleModel>[] both =
        [
            rig.Service(first).ScheduleAsync(draft.Id, input, default),
            rig.Service(second).ScheduleAsync(draft.Id, input, default),
        ];

        await Task.WhenAll(both).ContinueWith(_ => { }, TaskScheduler.Default);

        both.Count(x => x.IsCompletedSuccessfully).Should().Be(1);
        var refused = both.Single(x => x.IsFaulted).Exception!.InnerException.Should().BeOfType<AppException>().Which;
        ErrorStatus.Of(refused).Should().Be(409);
        refused.Error.Message.Should().Be("This draft is already planned for this channel and time.");
    }

    private async Task<(ScheduleStatus Plan, PublicationStatus Delivery)> StatusesAsync(string planId)
    {
        await using var db = rig.NewContext();
        var plan = await db.Schedules.AsNoTracking().SingleAsync(x => x.Id == planId);
        var delivery = await db.PublicationOperations.AsNoTracking().SingleAsync(x => x.ScheduleId == planId);
        return (plan.Status, delivery.Status);
    }

    private static async Task RefusedAsync(Func<Task> action, int status = 409)
    {
        var refused = (await FluentActions.Awaiting(action).Should().ThrowExactlyAsync<AppException>()).Which;
        ErrorStatus.Of(refused).Should().Be(status);
    }
}
