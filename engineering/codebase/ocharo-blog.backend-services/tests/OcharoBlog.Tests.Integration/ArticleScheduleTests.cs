using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Tests.Integration;

/// <summary>The scheduled pass and what may be scheduled.</summary>
public sealed class ArticleScheduleTests
{
    [Fact]
    public async Task PublishDue_ShouldPublishTheOthers_WhenOneStoryCannotGoLive()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var repository = harness.Get<IBlogRepository>();
        var at = harness.Clock.GetUtcNow();
        var incomplete = await InsertDueAsync(repository, "incomplete-story", at.AddMinutes(1), intro: null);
        var unreadable = await InsertDueAsync(repository, "unreadable-story", at.AddMinutes(2));
        await InsertDueAsync(repository, "good-story", at.AddMinutes(3));
        await BreakAsync(repository, unreadable);
        harness.Clock.Advance(TimeSpan.FromHours(1));

        var published = await articles.PublishDueAsync(CancellationToken.None);
        var again = await articles.PublishDueAsync(CancellationToken.None);
        var left = await repository.FindArticleAsync(incomplete.Id, CancellationToken.None);

        published.Should().Equal("good-story");
        again.Should().BeEmpty();
        left!.Status.Should().Be(ArticleStatus.Scheduled);
        left.Revision.Should().Be(1);
    }

    [Fact]
    public async Task ScheduleRefusal_ShouldNameWhatIsMissing_WhenAScheduledStoryCannotGoLive()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var repository = harness.Get<IBlogRepository>();
        var at = harness.Clock.GetUtcNow().AddDays(1);
        var incomplete = await InsertDueAsync(repository, "incomplete-story", at, intro: null);
        var ready = await InsertDueAsync(repository, "ready-story", at);

        var list = await articles.ListAsync(ArticleStatus.Scheduled, null, null, CancellationToken.None);
        var blocked = (await articles.GetAsync(incomplete.Id, CancellationToken.None)).ValueOrThrow();
        var free = (await articles.GetAsync(ready.Id, CancellationToken.None)).ValueOrThrow();
        var draft = (await articles.UnpublishAsync(incomplete.Id, 1, CancellationToken.None)).ValueOrThrow();

        blocked.ScheduleRefusal.Should().Be("Before publishing, add: introduction.");
        free.ScheduleRefusal.Should().BeNull();
        draft.ScheduleRefusal.Should().BeNull();
        list.Single(story => story.Slug == "incomplete-story").ScheduleRefusal.Should().Be(blocked.ScheduleRefusal);
        list.Single(story => story.Slug == "ready-story").ScheduleRefusal.Should().BeNull();
    }

    [Fact]
    public async Task PublishDue_ShouldReachEveryStory_WhenMoreWaitThanOneQueryReads()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var repository = harness.Get<IBlogRepository>();
        var at = harness.Clock.GetUtcNow();
        for (var i = 0; i < 55; i++)
            await InsertDueAsync(repository, $"incomplete-story-{i}", at.AddSeconds(i), intro: null);
        await InsertDueAsync(repository, "last-story", at.AddMinutes(5));
        harness.Clock.Advance(TimeSpan.FromHours(1));

        var published = await harness.Get<ArticleService>().PublishDueAsync(CancellationToken.None);

        published.Should().Equal("last-story");
    }

    [Fact]
    public async Task Schedule_ShouldRefuseAndKeepTheStoryLive_WhenItIsPublished()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var story = (await articles.CreateAsync(StoryInputs.Story("live-story"), CancellationToken.None))
            .ValueOrThrow();
        (await articles.PublishAsync(story.Id, 1, CancellationToken.None)).ValueOrThrow();

        var refused = Refusals.Of(await articles.ScheduleAsync(
            story.Id,
            2,
            harness.Clock.GetUtcNow().AddDays(1),
            CancellationToken.None));
        var live = (await articles.GetAsync(story.Id, CancellationToken.None)).ValueOrThrow();

        refused.Type.Should().Be(AppErrorType.Validation);
        live.Document.Status.Should().Be(ArticleStatus.Published);
        live.Revision.Should().Be(2);
    }

    private static async Task<ArticleRecord> InsertDueAsync(
        IBlogRepository repository,
        string slug,
        DateTimeOffset publishAt,
        string? intro = "An introduction.")
    {
        var document = new ArticleDocument
        {
            Slug = slug,
            Topic = "style",
            Status = ArticleStatus.Scheduled,
            Title = "A story",
            Excerpt = "An excerpt.",
            Intro = intro,
            Sections = [new ArticleSection("First", ["One paragraph."], null, null)],
            PublishAt = publishAt,
        };
        var record = ArticleService.ToRecord(Guid.NewGuid(), document, 1, publishAt, publishAt);
        return (await repository.InsertArticleAsync(record, "Scheduled", CancellationToken.None)).ValueOrThrow();
    }

    /// <summary>Leaves a scheduled story with a document no release can read.</summary>
    private static async Task BreakAsync(IBlogRepository repository, ArticleRecord record)
    {
        var broken = new ArticleRecord
        {
            Id = record.Id,
            Slug = record.Slug,
            Topic = record.Topic,
            Status = record.Status,
            PublishAt = record.PublishAt,
            Revision = 2,
            CreatedAt = record.CreatedAt,
            UpdatedAt = record.UpdatedAt,
            Json = """{"sections":"not a list"}""",
        };
        (await repository.UpdateArticleAsync(broken, 1, "Broken", CancellationToken.None)).ValueOrThrow();
    }
}
