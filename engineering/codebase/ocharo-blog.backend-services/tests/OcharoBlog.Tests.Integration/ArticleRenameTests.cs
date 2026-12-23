using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.Integration;

/// <summary>What a rename keeps: the former address, the links to the story and its earlier revisions.</summary>
public sealed class ArticleRenameTests
{
    [Fact]
    public async Task Update_ShouldKeepTheOldAddressAndItsLinks_WhenAStoryIsRenamed()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var settings = harness.Get<SiteSettingsService>();
        var repository = harness.Get<IBlogRepository>();
        var story = (await articles.CreateAsync(StoryInputs.Story("first-address"), CancellationToken.None))
            .ValueOrThrow();
        (await articles.PublishAsync(story.Id, 1, CancellationToken.None)).ValueOrThrow();
        var textile = (await articles.CreateAsync(StoryInputs.Textile("first-object"), CancellationToken.None))
            .ValueOrThrow();
        var linking = (await articles.CreateAsync(
            StoryInputs.Story("linking-story") with
            {
                RelatedSlugs = ["first-address"],
                TextileSlugs = ["first-object"],
            },
            CancellationToken.None)).ValueOrThrow();
        var site = await settings.GetAsync(CancellationToken.None);
        (await settings.SaveAsync(
            site.Settings with { FeaturedSlug = "first-address" },
            site.Revision,
            CancellationToken.None)).ValueOrThrow();

        (await articles.UpdateAsync(
            story.Id,
            StoryInputs.Story("second-address") with { ExpectedRevision = 2 },
            CancellationToken.None)).ValueOrThrow();
        (await articles.UpdateAsync(
            textile.Id,
            StoryInputs.Textile("second-object") with { ExpectedRevision = 1 },
            CancellationToken.None)).ValueOrThrow();
        var linked = (await articles.GetAsync(linking.Id, CancellationToken.None)).ValueOrThrow();
        var former = await repository.FindPublishedArticleByFormerSlugAsync("first-address", CancellationToken.None);
        var hidden = await repository.FindPublishedArticleByFormerSlugAsync("first-object", CancellationToken.None);
        var featured = await settings.GetAsync(CancellationToken.None);

        linked.Document.RelatedSlugs.Should().Equal("second-address");
        linked.Document.TextileSlugs.Should().Equal("second-object");
        linked.Revision.Should().Be(3);
        former!.Id.Should().Be(story.Id);
        hidden.Should().BeNull();
        featured.Settings.FeaturedSlug.Should().Be("second-address");
        featured.Revision.Should().Be(site.Revision + 2);
    }

    [Fact]
    public async Task Restore_ShouldFollowTheRename_WhenARevisionLinksTheOldAddress()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var story = (await articles.CreateAsync(StoryInputs.Story("first-address"), CancellationToken.None))
            .ValueOrThrow();
        var linking = (await articles.CreateAsync(
            StoryInputs.Story("linking-story") with { RelatedSlugs = ["first-address"] },
            CancellationToken.None)).ValueOrThrow();
        (await articles.UpdateAsync(
            story.Id,
            StoryInputs.Story("second-address") with { ExpectedRevision = 1 },
            CancellationToken.None)).ValueOrThrow();

        var restored = (await articles.RestoreAsync(linking.Id, 1, 2, CancellationToken.None)).ValueOrThrow();

        restored.Document.RelatedSlugs.Should().Equal("second-address");
    }

    [Fact]
    public async Task Restore_ShouldTakeTheOldAddressBack_WhenTheStoryWasRenamed()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var repository = harness.Get<IBlogRepository>();
        var story = (await articles.CreateAsync(StoryInputs.Story("first-address"), CancellationToken.None))
            .ValueOrThrow();
        (await articles.PublishAsync(story.Id, 1, CancellationToken.None)).ValueOrThrow();
        (await articles.UpdateAsync(
            story.Id,
            StoryInputs.Story("second-address") with { ExpectedRevision = 2 },
            CancellationToken.None)).ValueOrThrow();

        var restored = (await articles.RestoreAsync(story.Id, 1, 3, CancellationToken.None)).ValueOrThrow();
        var first = await repository.FindPublishedArticleByFormerSlugAsync("first-address", CancellationToken.None);
        var second = await repository.FindPublishedArticleByFormerSlugAsync("second-address", CancellationToken.None);

        restored.Document.Slug.Should().Be("first-address");
        first.Should().BeNull();
        second!.Id.Should().Be(story.Id);
    }

    [Fact]
    public async Task Create_ShouldIgnoreALinkToItself_WhenTheStoryNamesItsOwnAddress()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();

        var created = await harness.Get<ArticleService>().CreateAsync(
            StoryInputs.Story("own-address") with { RelatedSlugs = ["own-address"] },
            CancellationToken.None);

        created.ValueOrThrow().Document.RelatedSlugs.Should().BeEmpty();
    }
}
