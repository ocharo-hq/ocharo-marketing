using System.Data.Common;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A plan and its operation change together, and the desk's reads stay cheap.</summary>
public sealed class DeliveryPersistenceTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Cancel_ShouldNeverLeaveAQueuedPostOnACancelledPlan_WhenAQueueActionInterleaves()
    {
        await using var queueing = harness.Database.NewContext();
        var plan = await harness.PlanAsync(queueing);
        await harness.Service(queueing).VerifyAsync("telegram", default);
        Task<PublicationOperationModel>? queue = null;
        var commands = new Commands(async text =>
        {
            if (queue is not null || !text.Contains("publication_operations")) return;
            // The cancel has just read that no operation exists; the queue action gets half a second to slip in.
            queue = Task.Run(() => harness.QueueAsync(queueing, plan));
            await Task.WhenAny(queue, Task.Delay(500));
        });
        await using var cancelling = Watched(commands);

        try
        {
            await DeliveryHarness.Deliveries(cancelling)
                .CancelAsync(plan.Id, plan.ScheduledAt, harness.Clock.GetUtcNow(), default);
        }
        catch (AppException) { }
        queue.Should().NotBeNull();
        try { await queue!; }
        catch (AppException) { }

        var schedule = await harness.ScheduleAsync(plan.Id);
        await using var check = harness.Database.NewContext();
        var operation = await DeliveryHarness.Deliveries(check).FindOperationAsync(plan.Id, default);
        schedule.Status.Should().Be(ScheduleStatus.Cancelled);
        operation.Should().BeNull();
    }

    [Fact]
    public async Task Queue_ShouldLeaveNoPostUnderARevokedAccount_WhenARevocationInterleaves()
    {
        await using var revoking = harness.Database.NewContext();
        await harness.Service(revoking).VerifyAsync("telegram", default);
        var plan = await harness.PlanAsync(revoking);
        Task<int>? revoke = null;
        var commands = new Commands(async text =>
        {
            if (revoke is not null || !text.Contains("INSERT INTO marketing.publication_operations")) return;
            // The operation is written but not committed; the revocation gets half a second to miss it.
            revoke = Task.Run(() => DeliveryHarness.Deliveries(revoking)
                .RevokeConnectionAsync("telegram", "Revoked.", harness.Clock.GetUtcNow(), default));
            await Task.WhenAny(revoke, Task.Delay(500));
        });
        await using var queueing = Watched(commands);

        await harness.QueueAsync(queueing, plan);

        revoke.Should().NotBeNull();
        (await revoke!).Should().Be(1);
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Held);
    }

    [Fact]
    public async Task Cancel_ShouldCancelBoth_WhenThePostIsAlreadyQueued()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.PlanAsync(db);
        await harness.QueueAsync(db, plan);

        await DeliveryHarness.Deliveries(db).CancelAsync(plan.Id, plan.ScheduledAt, harness.Clock.GetUtcNow(), default);

        (await harness.ScheduleAsync(plan.Id)).Status.Should().Be(ScheduleStatus.Cancelled);
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Cancelled);
    }

    [Fact]
    public async Task ProcessNext_ShouldLookForExpiredLeasesOnce_WhenAPassRuns()
    {
        var expiries = 0;
        var commands = new Commands(text =>
        {
            if (text.Contains("lease_expires_at <=")) expiries++;
            return Task.CompletedTask;
        });
        await using var db = Watched(commands);

        await harness.Service(db).ProcessNextAsync(default);

        expiries.Should().Be(1);
    }

    [Fact]
    public async Task GetMetrics_ShouldReadThePostsLatestKnownValues()
    {
        await using (var db = harness.Database.NewContext())
        {
            Observe(db, "plan-a", "likes", 4, 1);
            Observe(db, "plan-a", "likes", 7, 2);
            Observe(db, "plan-a", "likes", null, 3);
            Observe(db, "plan-a", "views", null, 1);
            Observe(db, "plan-a", "views", null, 2);
            Observe(db, "plan-b", "likes", 0, 1);
            await db.SaveChangesAsync();
        }
        await using var reader = harness.Database.NewContext();

        var one = await DeliveryHarness.Deliveries(reader).GetMetricsAsync("plan-a", default);

        one.Observations.Select(x => (x.ScheduleId, x.Name, x.Value, x.Id)).Should().BeEquivalentTo(
            new (string, string, decimal?, string)[]
            {
                ("plan-a", "likes", 7, "plan-a-likes-2"),
                ("plan-a", "views", null, "plan-a-views-2"),
            });
        one.History.Should().HaveCount(5);
        one.HistoryTruncated.Should().BeFalse();
    }

    private void Observe(OcharoMarketingDbContext db, string plan, string name, decimal? value, int minute)
    {
        var id = $"{plan}-{name}-{minute}";
        db.MetricObservations.Add(new()
        {
            Id = id,
            ScheduleId = plan,
            Name = name,
            RecordedAt = harness.Clock.GetUtcNow().AddMinutes(minute).ToUnixTimeMilliseconds(),
            Json = MarketingJson.Write(new MetricObservationModel(
                id, plan, "x", "x", "9001", name, value, "observed", null, null)),
        });
    }

    private OcharoMarketingDbContext Watched(Commands commands) =>
        new(new DbContextOptionsBuilder<OcharoMarketingDbContext>()
            .UseNpgsql(harness.Database.ConnectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(commands)
            .Options);

    /// <summary>Tells a test about each command after the database answered it.</summary>
    private sealed class Commands(Func<string, Task> executed) : DbCommandInterceptor
    {
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            await executed(command.CommandText);
            return result;
        }

        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            await executed(command.CommandText);
            return result;
        }
    }
}
