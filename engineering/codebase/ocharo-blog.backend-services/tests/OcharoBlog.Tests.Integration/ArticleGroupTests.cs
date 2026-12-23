using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.Integration;

/// <summary>Which stories are one story in several languages, after a rename and after a restore.</summary>
public sealed class ArticleGroupTests
{
    [Theory]
    [InlineData("uz")]
    [InlineData("ru")]
    public async Task Translate_ShouldStartAGroupOfItsOwn_WhenAnOlderGroupStillNamesTheAddress(string language)
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var first = (await articles.CreateAsync(StoryInputs.Story("silk"), CancellationToken.None)).ValueOrThrow();
        (await articles.TranslateAsync(first.Id, "uz", CancellationToken.None)).ValueOrThrow();
        (await articles.UpdateAsync(
            first.Id,
            StoryInputs.Story("silk-road") with { TranslationKey = "silk", ExpectedRevision = 2 },
            CancellationToken.None)).ValueOrThrow();
        var second = (await articles.CreateAsync(StoryInputs.Story("silk"), CancellationToken.None)).ValueOrThrow();

        var edition = (await articles.TranslateAsync(second.Id, language, CancellationToken.None)).ValueOrThrow();
        var source = (await articles.GetAsync(second.Id, CancellationToken.None)).ValueOrThrow();
        var older = (await articles.GetAsync(first.Id, CancellationToken.None)).ValueOrThrow();

        edition.Document.TranslationKey.Should().Be("silk-2");
        source.Document.TranslationKey.Should().Be("silk-2");
        older.Document.TranslationKey.Should().Be("silk");
    }

    [Fact]
    public async Task Restore_ShouldKeepTheGroup_WhenTheRevisionIsOlderThanIt()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var story = (await articles.CreateAsync(StoryInputs.Story("pair"), CancellationToken.None)).ValueOrThrow();
        (await articles.TranslateAsync(story.Id, "uz", CancellationToken.None)).ValueOrThrow();

        var restored = (await articles.RestoreAsync(story.Id, 1, 2, CancellationToken.None)).ValueOrThrow();

        restored.Document.TranslationKey.Should().Be("pair");
        restored.Revision.Should().Be(3);
    }
}
