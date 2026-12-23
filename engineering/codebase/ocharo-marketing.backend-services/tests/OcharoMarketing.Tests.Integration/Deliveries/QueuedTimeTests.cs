using AwesomeAssertions;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Posts.Repositories;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>Queueing authorizes the time the person saw, and no other.</summary>
public sealed class QueuedTimeTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Queue_ShouldAuthorizeNothing_WhenAColleagueMovedThePlanFirst()
    {
        await using var db = harness.Database.NewContext();
        var seen = await harness.PlanAsync(db);
        await harness.Service(db).VerifyAsync("telegram", default);
        var soon = harness.Clock.GetUtcNow().AddMinutes(2);
        await MoveAsync(seen, soon);

        var refused = await FluentActions.Awaiting(() => QueueAsync(db, seen, Guid.NewGuid().ToString()))
            .Should().ThrowExactlyAsync<AppException>();

        refused.Which.Error.Metadata![MarketingErrors.ReasonKey].Should().Be(ConflictReasonConstants.ScheduleChanged);
        refused.Which.Error.Metadata![MarketingErrors.ScheduledAtKey].Should().Be(soon);
        harness.Clock.Advance(TimeSpan.FromMinutes(3));
        await harness.Service(db).ProcessNextAsync(default);
        harness.Telegram.Requests.Should().BeEmpty();
        (await DeliveryHarness.Deliveries(db).FindOperationAsync(seen.Id, default)).Should().BeNull();
    }

    [Fact]
    public async Task Queue_ShouldAnswerTheRepeatWithItsDelivery_WhenThePlanMovedAfterwards()
    {
        await using var db = harness.Database.NewContext();
        var seen = await harness.PlanAsync(db);
        await harness.Service(db).VerifyAsync("telegram", default);
        var id = Guid.NewGuid().ToString();
        await QueueAsync(db, seen, id);
        var tomorrow = harness.Clock.GetUtcNow().AddDays(1);
        await MoveAsync(seen, tomorrow);

        var repeat = await QueueAsync(db, seen, id);

        repeat.Id.Should().Be(id);
        repeat.DueAt.Should().Be(tomorrow);
    }

    private Task<PublicationOperationModel> QueueAsync(OcharoMarketingDbContext db, ScheduleModel seen, string id) =>
        harness.Service(db).QueueAsync(seen.Id, new(1, "telegram", 1, id, seen.ScheduledAt), default);

    private async Task MoveAsync(ScheduleModel plan, DateTimeOffset to)
    {
        await using var db = harness.Database.NewContext();
        await new PostRepository(db).MoveScheduleAsync(
            plan.Id, plan.ScheduledAt, to, harness.Clock.GetUtcNow(), default);
    }
}
