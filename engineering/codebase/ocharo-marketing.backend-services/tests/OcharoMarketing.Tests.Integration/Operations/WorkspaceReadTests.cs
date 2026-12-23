using AwesomeAssertions;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Domain.Generations.Entities;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Integration.Posts;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Operations;

/// <summary>The bounded reads the workspace is made of: the latest records, with all they name.</summary>
public sealed class WorkspaceReadTests : IAsyncLifetime
{
    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task LatestReads_ShouldKeepTheNewestAndTheNamed_WhenThereAreMoreThanTheLimit()
    {
        var planned = await rig.ApprovedAsync(PostRig.Input() with { Title = "Oldest" });
        for (var hour = 1; hour <= 3; hour++) await rig.PlannedAsync(planned, PostRig.Now.AddHours(hour));
        await using var db = rig.NewContext();
        foreach (var title in new[] { "Middle", "Newest" })
        {
            rig.Clock.Advance(TimeSpan.FromMinutes(1));
            await rig.Service(db).SaveDraftAsync(null, PostRig.Input() with { Title = title }, default);
        }
        await rig.Assets(db).SaveAsync(PostRig.Png, "second.png", "Test", "detail", default, "second");
        await rig.Assets(db).SaveAsync(PostRig.Png, "third.png", "Test", "detail", default, "third");
        var posts = new PostRepository(db);

        var plans = await posts.GetLatestSchedulesAsync(2, default);
        var drafts = await posts.GetLatestDraftsAsync(1, [planned.Id], default);
        var assets = await new AssetRepository(db).GetLatestAssetsAsync(1, ["front"], default);
        var totals = await new MarketingRepository(db).CountAsync(default);

        plans.Select(x => x.ScheduledAt).Should().Equal(PostRig.Now.AddHours(2), PostRig.Now.AddHours(3));
        plans.Should().AllSatisfy(x => x.DraftTitle.Should().Be("Oldest"));
        drafts.Select(x => x.Title).Should().Equal("Newest", "Oldest");
        assets.Select(x => x.Id).Should().Equal("third", "front");
        (totals.Products, totals.Assets, totals.Drafts, totals.Schedules, totals.GenerationJobs)
            .Should().Be((1, 3, 3, 3, 0));
    }

    [Fact]
    public async Task Jobs_ShouldListEveryUnfinishedOne_HoweverManyFinishedAfterIt()
    {
        await using var db = rig.NewContext();
        Add(db, "waiting", GenerationJobStatus.Queued, 0);
        Add(db, "running", GenerationJobStatus.Running, 1);
        Add(db, "done", GenerationJobStatus.Completed, 2);
        Add(db, "unsettled", GenerationJobStatus.Unknown, -1);
        Add(db, "newest", GenerationJobStatus.Failed, 3);
        await db.SaveChangesAsync();
        var marketing = new MarketingRepository(db);

        (await marketing.GetPendingJobsAsync(default)).Select(x => (x.Id, x.Status)).Should().Equal(
            ("waiting", GenerationJobStatus.Queued), ("running", GenerationJobStatus.Running));
        (await marketing.GetLatestJobsAsync(1, default)).Select(x => x.Id).Should().Equal(
            "newest", "running", "waiting", "unsettled");
    }

    private static void Add(OcharoMarketingDbContext db, string id, GenerationJobStatus status, int minute)
    {
        var at = PostRig.Now.AddMinutes(minute);
        var job = new GenerationJobModel(id, GenerationJobType.Card, "local", "Title", null, status, at, [], null);
        db.GenerationJobs.Add(new GenerationJobRecord
        {
            Id = id,
            Kind = job.Kind,
            Status = status,
            PayloadJson = "{}",
            Json = MarketingJson.Write(job),
            CreatedAt = at.ToUnixTimeMilliseconds(),
        });
    }
}
