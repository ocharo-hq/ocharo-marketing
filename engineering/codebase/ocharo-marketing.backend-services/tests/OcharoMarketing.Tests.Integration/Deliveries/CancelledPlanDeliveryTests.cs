using AwesomeAssertions;
using Npgsql;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Posts.Repositories;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>Covers a plan cancelled while its delivery stayed queued: it never goes out or blocks another.</summary>
public sealed class CancelledPlanDeliveryTests : IAsyncLifetime
{
    private readonly DeliveryHarness _harness = new();

    public Task InitializeAsync() => _harness.InitializeAsync();
    public Task DisposeAsync() => _harness.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Process_ShouldSkipTheCancelledPlanAndSendTheNextPost(bool isReplanned)
    {
        await using var db = _harness.Database.NewContext();
        var cancelled = await CancelledWhileQueuedAsync(db);
        if (isReplanned) await ReplanAsync(db, cancelled);
        var next = await _harness.PlanAsync(db);
        await _harness.QueueAsync(db, next);
        _harness.Clock.Advance(TimeSpan.FromMinutes(5));
        var service = _harness.Service(db);

        (await service.ProcessNextAsync(default)).Should().BeTrue();
        (await service.ProcessNextAsync(default)).Should().BeFalse("nothing else may go out");

        _harness.Telegram.Requests.Should().ContainSingle();
        (await _harness.ScheduleAsync(next.Id)).Status.Should().Be(ScheduleStatus.Published);
        (await _harness.ScheduleAsync(cancelled.Id)).Status.Should().Be(ScheduleStatus.Cancelled);
    }

    [Fact]
    public async Task Hold_ShouldLeaveTheCancelledPlanCancelled_WhenItsTimeWasPlannedAgain()
    {
        await using var db = _harness.Database.NewContext();
        var cancelled = await CancelledWhileQueuedAsync(db);
        var again = await ReplanAsync(db, cancelled);
        _harness.Configuration["Marketing:EnableLivePublishing"] = "false";

        (await _harness.Service(db).ProcessNextAsync(default)).Should().BeFalse();

        (await _harness.ScheduleAsync(cancelled.Id)).Status.Should().Be(ScheduleStatus.Cancelled);
        (await _harness.ScheduleAsync(again.Id)).Status.Should().Be(ScheduleStatus.Planned);
    }

    [Fact]
    public async Task Recover_ShouldAskTheOperator_WhenACancelledPlansDeliveryMayHaveGoneOut()
    {
        await using var db = _harness.Database.NewContext();
        var cancelled = await CancelledWhileQueuedAsync(db);
        await ReplanAsync(db, cancelled);
        await RunAsync($"""
            UPDATE marketing.publication_operations SET status = 'running', claim_token = 'gone',
                json = json || jsonb_build_object('status', 'running', 'dispatchStartedAt', '2026-12-01T08:00:00Z'),
                lease_expires_at = '2026-12-01T08:10:00Z', dispatch_started_at = '2026-12-01T08:00:00Z'
            WHERE schedule_id = '{cancelled.Id}'
            """);

        await _harness.Service(db).ProcessNextAsync(default);

        (await _harness.OperationAsync(cancelled.Id)).Status.Should().Be(PublicationStatus.Unknown);
        (await _harness.ScheduleAsync(cancelled.Id)).Status.Should().Be(ScheduleStatus.Cancelled);
        _harness.Telegram.Requests.Should().BeEmpty();
    }

    /// <summary>Queues a plan, then cancels the plan alone, as the earlier release's race left the two.</summary>
    private async Task<ScheduleModel> CancelledWhileQueuedAsync(OcharoMarketingDbContext db)
    {
        var plan = await _harness.PlanAsync(db);
        await _harness.QueueAsync(db, plan);
        await RunAsync($$"""
            UPDATE marketing.schedules SET status = 'cancelled', json = json || '{"status":"cancelled"}'
            WHERE id = '{{plan.Id}}'
            """);
        return plan;
    }

    /// <summary>Plans the same post for the same channel and time again.</summary>
    private static Task<ScheduleModel> ReplanAsync(OcharoMarketingDbContext db, ScheduleModel plan) =>
        new PostRepository(db).ScheduleAsync(
            plan with { Id = Guid.NewGuid().ToString("N"), Status = ScheduleStatus.Planned },
            default);

    private async Task RunAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_harness.Database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
