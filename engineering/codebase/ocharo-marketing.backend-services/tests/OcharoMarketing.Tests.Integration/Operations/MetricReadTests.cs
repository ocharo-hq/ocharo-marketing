using AwesomeAssertions;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Deliveries.Entities;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Deliveries.Repositories;
using OcharoMarketing.Persistence.Operations.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Integration.Posts;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Operations;

/// <summary>The saved metrics of every plan that went out, read at once.</summary>
public sealed class MetricReadTests : IAsyncLifetime
{
    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task GetMetrics_ShouldAnswerWhatEachPlansOwnReadDoes_WhenSeveralWentOut()
    {
        var draft = await rig.ApprovedAsync();
        var older = await PublishedAsync(draft, PostRig.Now.AddDays(1));
        var newer = await PublishedAsync(draft, PostRig.Now.AddDays(2));
        await rig.PlannedAsync(draft, PostRig.Now.AddDays(3));
        await using var db = rig.NewContext();
        Observe(db, older.Id, "Likes", 4, 10);
        Observe(db, older.Id, "Likes", 9, 20);
        // The last read of this metric failed: its last known value still answers.
        Observe(db, older.Id, "Likes", null, 30);
        Observe(db, older.Id, "Views", null, 30);
        Observe(db, newer.Id, "Likes", 1, 15);
        Attempt(db, older.Id, MetricReadType.Metrics, "succeeded", 20);
        Attempt(db, older.Id, MetricReadType.Metrics, "failed", 30);
        Attempt(db, older.Id, MetricReadType.Reconciliation, "other", 40);
        await db.SaveChangesAsync();
        var posts = new PostRepository(db);

        var metrics = await new OperationsRepository(db).GetMetricsAsync(10, 2, default);

        metrics.Select(x => x.ScheduleId).Should().Equal(newer.Id, older.Id);
        metrics[1].Observations.Select(x => (x.Name, x.Value)).Should().BeEquivalentTo(
            new (string, decimal?)[] { ("Likes", 9), ("Views", null) });
        metrics[1].LastAttempt!.Status.Should().Be("failed");
        metrics[1].History.Should().HaveCount(2);
        metrics[1].HistoryTruncated.Should().BeTrue();
        metrics[0].HistoryTruncated.Should().BeFalse();
        metrics[0].LastAttempt.Should().BeNull();
        var single = await new DeliveryRepository(db, posts).GetMetricsAsync(older.Id, default);
        metrics[1].Observations.Should().BeEquivalentTo(single.Observations);
        metrics[1].LastAttempt.Should().Be(single.LastAttempt);
        (await new OperationsRepository(db).GetMetricsAsync(1, 0, default)).Should().ContainSingle()
            .Which.History.Should().BeEmpty();
    }

    private async Task<ScheduleModel> PublishedAsync(DraftModel draft, DateTimeOffset at)
    {
        var plan = await rig.PlannedAsync(draft, at);
        await using var db = rig.NewContext();
        await PostRig.QueueAsync(db, plan, draft, PublicationStatus.Published);
        return plan;
    }

    private static void Observe(OcharoMarketingDbContext db, string planId, string name, decimal? value, int minute)
    {
        var at = PostRig.Now.AddMinutes(minute);
        var id = $"{planId}-{name}-{minute}";
        var observation = new MetricObservationModel(id, planId, "telegram", "telegram", "receipt", name, value,
            value is null ? "unavailable" : "available", value is null ? null : at, null);
        db.MetricObservations.Add(new MetricObservationRecord
        {
            Id = id,
            ScheduleId = planId,
            Name = name,
            RecordedAt = at.ToUnixTimeMilliseconds(),
            Json = MarketingJson.Write(observation),
        });
    }

    private static void Attempt(
        OcharoMarketingDbContext db, string planId, MetricReadType purpose, string status, int minute)
    {
        var at = PostRig.Now.AddMinutes(minute);
        db.MetricReadAttempts.Add(new MetricReadAttemptRecord
        {
            Id = $"{planId}-{purpose}-{minute}",
            Purpose = purpose,
            ScheduleId = planId,
            AttemptedAt = at.ToUnixTimeMilliseconds(),
            Json = MarketingJson.Write(new MetricAttemptModel(at, status, "Read")),
        });
    }
}
