using AwesomeAssertions;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Operations.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Entities;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Operations.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Integration.Posts;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Operations;

/// <summary>What the overview shows, counted in SQL over plans, deliveries and recorded posts.</summary>
public sealed class PostingCountsTests : IAsyncLifetime
{
    private static readonly DateTimeOffset WeekStart = PostRig.Now.AddDays(-2);
    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task CountPosting_ShouldCountPlansDeliveriesAndUnplannedPosts()
    {
        var draft = await rig.ApprovedAsync();
        await rig.PlannedAsync(draft, PostRig.Now.AddHours(1));
        var queued = await rig.PlannedAsync(draft, PostRig.Now.AddDays(3));
        await rig.PlannedAsync(draft, PostRig.Now.AddDays(20));
        await rig.ApprovedAsync();
        var archived = await rig.ApprovedAsync();
        await using var db = rig.NewContext();
        await new PostRepository(db).ArchiveDraftAsync(archived.Id, PostRig.Now, default);
        await PostRig.QueueAsync(db, queued, draft);
        var later = PostRig.Now.AddHours(2);

        var counts = await new OperationsRepository(db).CountPostingAsync(
            later, WeekStart, WeekStart.AddDays(7), default);
        var overdue = await new PostRepository(db).GetOverdueSchedulesAsync(later, 10, default);
        var late = await new OperationsRepository(db).GetAttentionDeliveriesAsync(
            PostRig.Now.AddDays(4), 10, default);
        var onTime = await new OperationsRepository(db).GetAttentionDeliveriesAsync(later, 10, default);

        (counts.ApprovedUnplanned, counts.Queued, counts.Running, counts.Failed).Should().Be((1, 1, 0, 0));
        var telegram = counts.Channels.Should().ContainSingle().Which;
        (telegram.Channel, telegram.UpcomingPlans, telegram.DuePlans).Should().Be((ChannelType.Telegram, 1, 1));
        telegram.LastObservedAt.Should().BeNull();
        overdue.Should().ContainSingle().Which.ScheduledAt.Should().Be(PostRig.Now.AddHours(1));
        late.Should().ContainSingle().Which.ScheduleId.Should().Be(queued.Id);
        onTime.Should().BeEmpty();
    }

    [Fact]
    public async Task CountPosting_ShouldCountARecordedPostOnce_WhenItIsConfirmedOrObservedAgain()
    {
        var draft = await rig.ApprovedAsync();
        var confirmed = await rig.PlannedAsync(draft, PostRig.Now.AddDays(1));
        await using var db = rig.NewContext();
        await PostRig.QueueAsync(db, confirmed, draft, PublicationStatus.Published);
        Record(db, "https://example.test/confirmed", confirmed.Id, PostRig.Now.AddHours(-3));
        Record(db, "https://example.test/by-hand", null, PostRig.Now.AddHours(-2));
        Record(db, "https://example.test/by-hand", null, PostRig.Now.AddHours(-1));
        Record(db, "https://example.test/old", null, PostRig.Now.AddDays(-9), PostRig.Now.AddDays(-10));
        await db.SaveChangesAsync();
        var operations = new OperationsRepository(db);

        var counts = await operations.CountPostingAsync(PostRig.Now, WeekStart, WeekStart.AddDays(7), default);
        var latest = await operations.GetLatestObservationsAsync(2, default);

        counts.Observations.Should().Be(4);
        var telegram = counts.Channels.Should().ContainSingle().Which;
        (telegram.ConfirmedReceipts, telegram.ManualPosts).Should().Be((1, 1));
        telegram.LastObservedAt.Should().Be(PostRig.Now.AddHours(-1));
        latest.Select(x => x.Observation.ObservedAt).Should().Equal(
            PostRig.Now.AddHours(-1), PostRig.Now.AddHours(-2));
    }

    private static void Record(
        OcharoMarketingDbContext db,
        string url,
        string? planId,
        DateTimeOffset observedAt,
        DateTimeOffset? publishedAt = null)
    {
        var id = Guid.NewGuid().ToString("D");
        var input = new EngagementInput(id, ChannelType.Telegram, url, "Post", planId,
            publishedAt ?? PostRig.Now.AddHours(-4), observedAt, 1, null, null, null, null, null, null, null, null,
            "Seen");
        db.Metadata.Add(new MetadataRecord
        {
            Id = "operations:engagement:" + id,
            Json = MarketingJson.Write(new EngagementObservationModel(input, observedAt, "reviewer")),
        });
    }
}
