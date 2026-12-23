using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.Integration;

/// <summary>Language editions: their address, their group and the publications that have them.</summary>
public sealed class ArticleEditionTests
{
    [Fact]
    public async Task Translate_ShouldMakeAnEditionThatSaves_WhenTheSourceAddressIsAtItsLimit()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var source = (await articles.CreateAsync(StoryInputs.Story(new string('a', 90)), CancellationToken.None))
            .ValueOrThrow();

        var edition = (await articles.TranslateAsync(source.Id, "uz", CancellationToken.None)).ValueOrThrow();
        var saved = await articles.UpdateAsync(
            edition.Id,
            StoryInputs.Story(edition.Document.Slug) with
            {
                Language = "uz",
                TranslationKey = edition.Document.TranslationKey,
                ExpectedRevision = 1,
            },
            CancellationToken.None);

        edition.Document.Slug.Should().HaveLength(90).And.EndWith("a-uz");
        saved.ValueOrThrow().Revision.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Translate_ShouldMakeOneEdition_WhenTwoEditorsAskAtOnce(bool grouped)
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var source = (await articles.CreateAsync(StoryInputs.Story("shared-story"), CancellationToken.None))
            .ValueOrThrow();
        if (grouped) (await articles.TranslateAsync(source.Id, "ru", CancellationToken.None)).ValueOrThrow();

        var results = await Task.WhenAll(
            Task.Run(() => harness.Get<ArticleService>().TranslateAsync(source.Id, "uz", CancellationToken.None)),
            Task.Run(() => harness.Get<ArticleService>().TranslateAsync(source.Id, "uz", CancellationToken.None)));
        var editions = await articles.ListAsync(null, null, "shared-story", CancellationToken.None, "uz");
        var after = (await articles.GetAsync(source.Id, CancellationToken.None)).ValueOrThrow();

        var refused = results.Where(result => result.IsFailure(out _, out _)).Should().ContainSingle().Subject;
        Refusals.Of(refused).Type.Should().Be(AppErrorType.Conflict);
        editions.Should().ContainSingle();
        after.Document.TranslationKey.Should().Be("shared-story");
        after.Revision.Should().Be(2);
    }

    [Fact]
    public async Task Edition_ShouldBeRefused_WhenThePublicationHasEnglishPagesOnly()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var source = (await articles.CreateAsync(StoryInputs.Textile("an-object"), CancellationToken.None))
            .ValueOrThrow();

        var translated = Refusals.Of(await articles.TranslateAsync(source.Id, "uz", CancellationToken.None));
        var created = Refusals.Of(await articles.CreateAsync(
            StoryInputs.Textile("another-object") with { Language = "uz" },
            CancellationToken.None));
        var after = (await articles.GetAsync(source.Id, CancellationToken.None)).ValueOrThrow();

        translated.Type.Should().Be(AppErrorType.Validation);
        created.Type.Should().Be(AppErrorType.Validation);
        created.Message.Should().Contain("English");
        after.Revision.Should().Be(1);
    }
}
