using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Tests.Integration;

/// <summary>Topic saves are revision-checked, and a topic goes only when no live story needs it.</summary>
public sealed class TopicSaveTests
{
    private static readonly TopicDocument Seasonal = new("seasonal", "Seasonal", "Season", "Clothes by season.", 9);

    [Fact]
    public async Task Save_ShouldRefuseAsConflict_WhenAnotherEditorSavedTheTopic()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var topics = harness.Get<TopicService>();

        var created = (await topics.SaveAsync(Seasonal, 0, CancellationToken.None)).ValueOrThrow();
        var renamed = (await topics.SaveAsync(Seasonal with { Name = "Seasons" }, 1, CancellationToken.None))
            .ValueOrThrow();
        var stale = Refusals.Of(await topics.SaveAsync(Seasonal with { Name = "Late" }, 1, CancellationToken.None));
        var taken = Refusals.Of(await topics.SaveAsync(Seasonal, 0, CancellationToken.None));
        var unnamed = Refusals.Of(await topics.SaveAsync(Seasonal, null, CancellationToken.None));
        var stored = await StoredAsync(topics);

        created.Revision.Should().Be(1);
        renamed.Revision.Should().Be(2);
        stale.Type.Should().Be(AppErrorType.Conflict);
        taken.Type.Should().Be(AppErrorType.Conflict);
        unnamed.Type.Should().Be(AppErrorType.Validation);
        stored!.Name.Should().Be("Seasons");
        stored.Revision.Should().Be(2);
    }

    [Fact]
    public async Task Delete_ShouldWaitForLiveStoriesOnly_WhenTheTopicHasStories()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var topics = harness.Get<TopicService>();
        (await topics.SaveAsync(Seasonal, 0, CancellationToken.None)).ValueOrThrow();
        var story = (await articles.CreateAsync(
            StoryInputs.Story("seasonal-story") with { Topic = "seasonal" },
            CancellationToken.None)).ValueOrThrow();

        var blocked = Refusals.Of(await topics.DeleteAsync("seasonal", CancellationToken.None));
        (await articles.ArchiveAsync(story.Id, 1, CancellationToken.None)).ValueOrThrow();
        var deleted = await topics.DeleteAsync("seasonal", CancellationToken.None);
        var returned = Refusals.Of(await articles.UnpublishAsync(story.Id, 2, CancellationToken.None));
        var stored = await StoredAsync(topics);

        blocked.Type.Should().Be(AppErrorType.Conflict);
        deleted.ValueOrThrow().Should().Be("seasonal");
        returned.Type.Should().Be(AppErrorType.Validation);
        returned.Message.Should().Contain("'seasonal' was deleted");
        stored.Should().BeNull();
    }

    [Fact]
    public async Task Restore_ShouldRefuse_WhenTheRevisionNamesADeletedTopic()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var topics = harness.Get<TopicService>();
        (await topics.SaveAsync(Seasonal, 0, CancellationToken.None)).ValueOrThrow();
        var story = (await articles.CreateAsync(
            StoryInputs.Story("moved-story") with { Topic = "seasonal" },
            CancellationToken.None)).ValueOrThrow();
        (await articles.UpdateAsync(
            story.Id,
            StoryInputs.Story("moved-story") with { ExpectedRevision = 1 },
            CancellationToken.None)).ValueOrThrow();
        (await topics.DeleteAsync("seasonal", CancellationToken.None)).ValueOrThrow();

        var refused = Refusals.Of(await articles.RestoreAsync(story.Id, 1, 2, CancellationToken.None));
        var after = (await articles.GetAsync(story.Id, CancellationToken.None)).ValueOrThrow();

        refused.Type.Should().Be(AppErrorType.Validation);
        refused.Message.Should().Contain("seasonal");
        after.Document.Topic.Should().Be("style");
        after.Revision.Should().Be(2);
    }

    private static async Task<TopicModel?> StoredAsync(TopicService topics)
    {
        return (await topics.GetAllAsync(CancellationToken.None)).SingleOrDefault(topic => topic.Key == "seasonal");
    }
}
