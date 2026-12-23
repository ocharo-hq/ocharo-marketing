using OcharoBlog.Application.Blog;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Tests.Integration;

/// <summary>A save that links a story while another editor renames that story.</summary>
public sealed class ArticleLinkRaceTests
{
    private const int Rounds = 30;

    [Fact]
    public async Task Save_ShouldLinkTheNewAddress_WhenTheRenameCommitsAfterTheLinksWereChecked()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var repository = harness.Get<IBlogRepository>();
        var story = (await articles.CreateAsync(StoryInputs.Story("before"), CancellationToken.None)).ValueOrThrow();
        var guide = (await articles.CreateAsync(StoryInputs.Story("guide"), CancellationToken.None)).ValueOrThrow();
        var saved = (await repository.FindArticleAsync(guide.Id, CancellationToken.None))!;
        var linked = BlogJson.Read<ArticleDocument>(saved.Json) with { RelatedSlugs = ["before", "guide-two"] };
        (await articles.CreateAsync(StoryInputs.Story("guide-two"), CancellationToken.None)).ValueOrThrow();
        (await articles.UpdateAsync(
            story.Id,
            StoryInputs.Story("after") with { ExpectedRevision = 1 },
            CancellationToken.None)).ValueOrThrow();

        var updated = (await repository.UpdateArticleAsync(
            ArticleService.ToRecord(guide.Id, linked, 2, saved.CreatedAt, saved.UpdatedAt),
            1,
            "Linked",
            CancellationToken.None)).ValueOrThrow();
        var inserted = (await repository.InsertArticleAsync(
            ArticleService.ToRecord(Guid.NewGuid(), linked with { Slug = "new" }, 1, saved.CreatedAt, saved.UpdatedAt),
            "Created",
            CancellationToken.None)).ValueOrThrow();

        BlogJson.Read<ArticleDocument>(updated.Json).RelatedSlugs.Should().Equal("after", "guide-two");
        BlogJson.Read<ArticleDocument>(inserted.Json).RelatedSlugs.Should().Equal("after", "guide-two");
    }

    [Fact]
    public async Task Save_ShouldLeaveNoOldAddress_WhenItRunsWithTheRename()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var stale = 0;
        var both = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var (address, next) = ($"target-{round}", $"renamed-{round}");
            var target = (await articles.CreateAsync(StoryInputs.Story(address), CancellationToken.None))
                .ValueOrThrow();
            var guide = (await articles.CreateAsync(StoryInputs.Story($"guide-{round}"), CancellationToken.None))
                .ValueOrThrow();

            var results = await Task.WhenAll(
                Task.Run(() => harness.Get<ArticleService>().UpdateAsync(
                    target.Id,
                    StoryInputs.Story(next) with { ExpectedRevision = 1 },
                    CancellationToken.None)),
                Task.Run(() => harness.Get<ArticleService>().UpdateAsync(
                    guide.Id,
                    StoryInputs.Story($"guide-{round}") with { RelatedSlugs = [address], ExpectedRevision = 1 },
                    CancellationToken.None)));

            if (results.Any(result => result.IsFailure(out _, out _))) continue;
            both++;
            var after = (await articles.GetAsync(guide.Id, CancellationToken.None)).ValueOrThrow();
            if (!after.Document.RelatedSlugs.SequenceEqual([next])) stale++;
        }

        both.Should().BePositive();
        stale.Should().Be(0, $"of {both} rounds in which both saves succeeded");
    }
}
