using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Tests.Integration;

/// <summary>A list over its limit is refused with the limit named, never cut short.</summary>
public sealed class ArticleLimitTests
{
    [Fact]
    public async Task Create_ShouldRefuseAndNameTheLimit_WhenAListIsTooLong()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var stories = await articles.ListAsync(ArticleStatus.Published, null, null, CancellationToken.None);
        var objects = Names("object", 13);
        foreach (var slug in objects)
            (await articles.CreateAsync(StoryInputs.Textile(slug), CancellationToken.None)).ValueOrThrow();
        var story = StoryInputs.Story("long-lists");

        var pieces = Refusals.Of(await articles.CreateAsync(
            story with { ProductIds = Names("piece", 7) },
            CancellationToken.None));
        var pieceId = Refusals.Of(await articles.CreateAsync(
            story with { ProductIds = [new string('x', 65)] },
            CancellationToken.None));
        var tags = Refusals.Of(await articles.CreateAsync(
            story with { Places = Names("place", 13) },
            CancellationToken.None));
        var related = Refusals.Of(await articles.CreateAsync(
            story with { RelatedSlugs = stories.Take(4).Select(s => s.Slug).ToList() },
            CancellationToken.None));
        var textiles = Refusals.Of(await articles.CreateAsync(
            story with { TextileSlugs = objects },
            CancellationToken.None));

        pieces.Message.Should().Contain("up to 6 pieces");
        pieceId.Message.Should().Contain("64 characters");
        tags.Message.Should().Contain("up to 12 tags");
        related.Message.Should().Contain("up to 3 related");
        textiles.Message.Should().Contain("up to 12 Atlas objects");
        new[] { pieces, pieceId, tags, related, textiles }
            .Should().OnlyContain(error => error.Type == AppErrorType.Validation);
    }

    [Fact]
    public async Task Create_ShouldKeepEveryEntry_WhenEachListIsAtItsLimit()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var articles = harness.Get<ArticleService>();
        var stories = await articles.ListAsync(ArticleStatus.Published, null, null, CancellationToken.None);

        var created = (await articles.CreateAsync(
            StoryInputs.Story("full-lists") with
            {
                ProductIds = Names("piece", 6),
                Places = Names("place", 12),
                RelatedSlugs = stories.Take(3).Select(s => s.Slug).ToList(),
            },
            CancellationToken.None)).ValueOrThrow();

        created.Document.ProductIds.Should().HaveCount(6);
        created.Document.Places.Should().HaveCount(12);
        created.Document.RelatedSlugs.Should().HaveCount(3);
    }

    private static List<string> Names(string name, int count)
    {
        return Enumerable.Range(1, count).Select(n => $"{name}-{n}").ToList();
    }
}
