using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.Integration;

/// <summary>The story the home page features, across renames.</summary>
public sealed class FeaturedStoryTests
{
    private const int Rounds = 30;

    [Fact]
    public async Task Save_ShouldFeatureTheCurrentAddress_WhenTheStoryWasRenamedMeanwhile()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var settings = harness.Get<SiteSettingsService>();
        var story = (await articles.CreateAsync(StoryInputs.Story("before"), CancellationToken.None)).ValueOrThrow();
        (await articles.UpdateAsync(
            story.Id,
            StoryInputs.Story("after") with { ExpectedRevision = 1 },
            CancellationToken.None)).ValueOrThrow();
        var site = await settings.GetAsync(CancellationToken.None);

        var saved = (await settings.SaveAsync(
            site.Settings with { FeaturedSlug = " before " },
            site.Revision,
            CancellationToken.None)).ValueOrThrow();
        var stored = await settings.GetAsync(CancellationToken.None);

        saved.Settings.FeaturedSlug.Should().Be("after");
        stored.Settings.FeaturedSlug.Should().Be("after");
        stored.Revision.Should().Be(saved.Revision);
    }

    [Fact]
    public async Task Save_ShouldBeRefused_WhenNoStoryEverHadTheAddress()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var settings = harness.Get<SiteSettingsService>();
        var site = await settings.GetAsync(CancellationToken.None);

        var refused = await settings.SaveAsync(
            site.Settings with { FeaturedSlug = "never-was" },
            site.Revision,
            CancellationToken.None);
        var cleared = await settings.SaveAsync(
            site.Settings with { FeaturedSlug = "" },
            site.Revision,
            CancellationToken.None);

        Refusals.Status(Refusals.Of(refused)).Should().Be(400);
        Refusals.Of(refused).Message.Should().Contain("never-was");
        cleared.ValueOrThrow().Settings.FeaturedSlug.Should().BeNull();
    }

    [Fact]
    public async Task Save_ShouldLeaveNoOldAddress_WhenItRunsWithTheRename()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var settings = harness.Get<SiteSettingsService>();
        var stale = 0;
        var both = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var (address, next) = ($"target-{round}", $"renamed-{round}");
            var target = (await articles.CreateAsync(StoryInputs.Story(address), CancellationToken.None))
                .ValueOrThrow();
            var site = await settings.GetAsync(CancellationToken.None);

            var rename = Task.Run(() => harness.Get<ArticleService>().UpdateAsync(
                target.Id,
                StoryInputs.Story(next) with { ExpectedRevision = 1 },
                CancellationToken.None));
            var feature = Task.Run(() => harness.Get<SiteSettingsService>().SaveAsync(
                site.Settings with { FeaturedSlug = address },
                site.Revision,
                CancellationToken.None));

            if ((await rename).IsFailure(out _, out _) || (await feature).IsFailure(out _, out _)) continue;
            both++;
            if ((await settings.GetAsync(CancellationToken.None)).Settings.FeaturedSlug != next) stale++;
        }

        both.Should().BePositive();
        stale.Should().Be(0, $"of {both} rounds in which both saves succeeded");
    }
}
