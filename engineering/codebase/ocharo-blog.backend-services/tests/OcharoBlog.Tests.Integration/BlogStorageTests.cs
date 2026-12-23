using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Tests.Integration;

/// <summary>What the store answers and refuses: media records, the settings' images and the bounded reads.</summary>
public sealed class BlogStorageTests
{
    [Fact]
    public async Task SaveMedia_ShouldKeepOneRecord_WhenTheSameImageArrivesTenTimesAtOnce()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var sha256 = new string('a', 64);

        await Task.WhenAll(Enumerable.Range(0, 10).Select(n => Task.Run(() =>
            harness.Get<IBlogRepository>().SaveMediaAsync(Image(sha256, n), CancellationToken.None))));
        var stored = await harness.Get<IBlogRepository>().GetMediaAsync(CancellationToken.None);

        stored.Where(image => image.Sha256 == sha256).Should().ContainSingle();
    }

    [Fact]
    public async Task SaveSettings_ShouldRefuseAndNameTheImage_WhenItWasNeverUploaded()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var settings = harness.Get<SiteSettingsService>();
        var site = await settings.GetAsync(CancellationToken.None);
        var unknown = new string('b', 64);

        var logo = Refusals.Of(await settings.SaveAsync(
            site.Settings with { LogoSha256 = unknown },
            site.Revision,
            CancellationToken.None));
        var hero = Refusals.Of(await settings.SaveAsync(
            site.Settings with { HeroSha256 = unknown },
            site.Revision,
            CancellationToken.None));
        var band = Refusals.Of(await settings.SaveAsync(
            site.Settings with { BandSha256 = unknown },
            site.Revision,
            CancellationToken.None));
        var cleared = (await settings.SaveAsync(
            site.Settings with { HeroSha256 = " " },
            site.Revision,
            CancellationToken.None)).ValueOrThrow();

        logo.Message.Should().Contain("logo");
        hero.Message.Should().Contain("hero image");
        band.Message.Should().Contain("band image");
        cleared.Settings.HeroSha256.Should().BeNull();
        cleared.Revision.Should().Be(site.Revision + 1);
    }

    [Fact]
    public async Task IsMediaPublic_ShouldFollowPublishedCoversAndSettings_WhenAsked()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var repository = harness.Get<IBlogRepository>();
        var sha256 = new string('c', 64);
        await repository.SaveMediaAsync(Image(sha256, 0), CancellationToken.None);
        var story = (await articles.CreateAsync(
            StoryInputs.Story("covered-story") with { Cover = new ArticleCover(sha256, "Alt.", "Caption.", null) },
            CancellationToken.None)).ValueOrThrow();
        var site = await harness.Get<SiteSettingsService>().GetAsync(CancellationToken.None);

        var draft = await repository.IsMediaPublicAsync(sha256, CancellationToken.None);
        (await articles.PublishAsync(story.Id, 1, CancellationToken.None)).ValueOrThrow();
        var published = await repository.IsMediaPublicAsync(sha256, CancellationToken.None);
        (await articles.ArchiveAsync(story.Id, 2, CancellationToken.None)).ValueOrThrow();
        var archived = await repository.IsMediaPublicAsync(sha256, CancellationToken.None);
        var logo = await repository.IsMediaPublicAsync(site.Settings.LogoSha256!, CancellationToken.None);

        draft.Should().BeFalse();
        published.Should().BeTrue();
        archived.Should().BeFalse();
        logo.Should().BeTrue();
    }

    [Fact]
    public async Task GetPublished_ShouldReturnOnePublicationAndLanguage_WhenBothAreNamed()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var repository = harness.Get<IBlogRepository>();
        var source = (await articles.CreateAsync(StoryInputs.Story("english-story"), CancellationToken.None))
            .ValueOrThrow();
        (await articles.PublishAsync(source.Id, 1, CancellationToken.None)).ValueOrThrow();
        var edition = (await articles.TranslateAsync(source.Id, "uz", CancellationToken.None)).ValueOrThrow();
        (await articles.PublishAsync(edition.Id, 1, CancellationToken.None)).ValueOrThrow();

        var all = await repository.GetPublishedArticlesAsync(null, null, CancellationToken.None);
        var english = await repository.GetPublishedArticlesAsync("blog", "en", CancellationToken.None);
        var uzbek = await repository.GetPublishedArticlesAsync("blog", "uz", CancellationToken.None);
        var atlas = await repository.GetPublishedArticlesAsync("atlas", null, CancellationToken.None);

        all.Should().HaveCount(32);
        english.Should().HaveCount(31).And.BeInDescendingOrder(story => story.PublishedAt);
        uzbek.Should().ContainSingle().Which.Id.Should().Be(edition.Id);
        atlas.Should().BeEmpty();
    }

    [Fact]
    public async Task GetDue_ShouldReturnTheEarliestLeft_WhenLimitedAndSkipping()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var repository = harness.Get<IBlogRepository>();
        var now = harness.Clock.GetUtcNow();
        var ids = new List<Guid>();
        foreach (var hours in new[] { 1, 2, 3, 9 })
        {
            var story = (await articles.CreateAsync(StoryInputs.Story($"due-{hours}"), CancellationToken.None))
                .ValueOrThrow();
            (await articles.ScheduleAsync(story.Id, 1, now.AddHours(hours), CancellationToken.None)).ValueOrThrow();
            ids.Add(story.Id);
        }

        var first = await repository.GetDueArticlesAsync(now.AddHours(4), [], 2, CancellationToken.None);
        var rest = await repository.GetDueArticlesAsync(now.AddHours(4), [ids[0]], 5, CancellationToken.None);

        first.Select(story => story.Id).Should().Equal(ids[0], ids[1]);
        rest.Select(story => story.Id).Should().Equal(ids[1], ids[2]);
    }

    [Fact]
    public async Task Revisions_ShouldListNewestFirst_WhenAStoryWasSavedTwice()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var story = (await articles.CreateAsync(StoryInputs.Story("saved-twice"), CancellationToken.None))
            .ValueOrThrow();
        (await articles.UpdateAsync(
            story.Id,
            StoryInputs.Story("saved-twice") with { ExpectedRevision = 1, ChangeSummary = "Second" },
            CancellationToken.None)).ValueOrThrow();

        var revisions = (await articles.RevisionsAsync(story.Id, CancellationToken.None)).ValueOrThrow();
        var missing = Refusals.Of(await articles.RevisionsAsync(Guid.NewGuid(), CancellationToken.None));

        revisions.Select(revision => (revision.Revision, revision.Summary))
            .Should().Equal((2, "Second"), (1, "Created"));
        missing.Type.Should().Be(AppErrorType.NotFound);
    }

    private static MediaBlobRecord Image(string sha256, int copy)
    {
        return new MediaBlobRecord
        {
            Sha256 = sha256,
            FileName = $"copy-{copy}.png",
            ContentType = "image/png",
            ByteLength = 1,
            StoredAt = BlogHarness.Start,
        };
    }
}
