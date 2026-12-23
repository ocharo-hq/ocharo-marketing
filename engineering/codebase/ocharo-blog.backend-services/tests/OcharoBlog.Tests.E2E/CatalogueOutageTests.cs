using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Infrastructure.Blog;

namespace OcharoBlog.Tests.E2E;

public sealed class CatalogueOutageTests
{
    private const string Heading = "The catalogue is unavailable right now";

    [Theory]
    [InlineData("/catalogue/")]
    [InlineData("/catalogue/pieces/nimcha/")]
    [InlineData("/catalogue/collections/woven-days/")]
    [InlineData("/catalogue/editions/384b3efa-1b92-42f2-9a87-1be3f285bd00/")]
    public async Task CatalogueRoute_ShouldAnswer503WithTheSitesPage_WhenTheReleaseCannotBeRead(string path)
    {
        await using var harness = Harness(new StubCatalogueFeed { Snapshot = CatalogueSnapshot.Unavailable });
        using var client = harness.Anonymous();

        using var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (response.Headers.RetryAfter?.Delta).Should().Be(TimeSpan.FromMinutes(1));
        (response.Headers.CacheControl?.NoStore).Should().BeTrue();
        (response.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
        html.Should().Contain("publication catalogue");
        html.Should().Contain(Heading);
        html.Should().Contain("noindex,nofollow");
    }

    [Theory]
    [InlineData(500, 503, 503)]
    [InlineData(404, 200, 404)]
    public async Task CatalogueRoute_ShouldTellAnOutageFromAWithdrawal_WhenThePlatformRefusesTheFeed(
        int upstream,
        int home,
        int piece)
    {
        await using var harness = new BlogHarness(
            seed: false,
            catalogueUrl: "https://catalogue.example.test",
            services: services => services
                .AddHttpClient<ICatalogueFeed, CatalogueFeed>()
                .ConfigurePrimaryHttpMessageHandler(() => new RefusingHandler((HttpStatusCode)upstream)));
        using var client = harness.Anonymous();

        using var homeAnswer = await client.GetAsync("/catalogue/");
        using var pieceAnswer = await client.GetAsync("/catalogue/pieces/nimcha/");

        ((int)homeAnswer.StatusCode).Should().Be(home);
        ((int)pieceAnswer.StatusCode).Should().Be(piece);
    }

    [Fact]
    public async Task CatalogueRoute_ShouldAnswer404_WhenItsShapeIsUnknownDuringAnOutage()
    {
        await using var harness = Harness(new StubCatalogueFeed { Snapshot = CatalogueSnapshot.Unavailable });
        using var client = harness.Anonymous();

        using var response = await client.GetAsync("/catalogue/nothing/");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Piece_ShouldAnswer404AtOnce_WhenTheReleaseIsWithdrawn()
    {
        var feed = new StubCatalogueFeed(StubCatalogueFeed.Nimcha);
        await using var harness = Harness(feed);
        using var client = harness.Anonymous();

        using var released = await client.GetAsync("/catalogue/pieces/nimcha/");
        feed.Snapshot = CatalogueSnapshot.NotReleased;
        using var withdrawn = await client.GetAsync("/catalogue/pieces/nimcha/");

        released.StatusCode.Should().Be(HttpStatusCode.OK);
        withdrawn.StatusCode.Should().Be(HttpStatusCode.NotFound);
        feed.FreshReads.Count.Should().Be(2);
    }

    [Fact]
    public async Task Preview_ShouldShowTheOutagePageWith200_WhenTheReleaseCannotBeRead()
    {
        await using var harness = Harness(new StubCatalogueFeed { Snapshot = CatalogueSnapshot.Unavailable });
        using var client = harness.Client();

        using var response = await client.GetAsync("/preview/apps/catalogue/");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain(Heading);
    }

    [Fact]
    public async Task GuideAndStory_ShouldStayReadableWithoutPieces_WhenTheReleaseCannotBeRead()
    {
        var feed = new StubCatalogueFeed(StubCatalogueFeed.Nimcha);
        await using var harness = Harness(feed, seed: true);
        using var client = harness.Client();
        await PublicContent.PublishAsync(client, PublicContent.Guide("a-guide", "nimcha"));
        await PublicContent.PublishAsync(client, PublicContent.Story("a-story", "nimcha"));

        var guide = await client.GetStringAsync("/wear/guides/a-guide/");
        var story = await client.GetStringAsync("/journal/a-story/");
        feed.Snapshot = CatalogueSnapshot.Unavailable;
        var guideWithout = await client.GetStringAsync("/wear/guides/a-guide/");
        var storyWithout = await client.GetStringAsync("/journal/a-story/");

        guide.Should().Contain("Contemporary pieces to explore");
        story.Should().Contain("Pieces in this story");
        guideWithout.Should().Contain("A considered occasion").And.NotContain("Contemporary pieces to explore");
        storyWithout.Should().Contain("A considered occasion").And.NotContain("Pieces in this story");
    }

    [Fact]
    public async Task Export_ShouldBeRefusedWhereItShowsPieces_WhenTheReleaseCannotBeRead()
    {
        var feed = new StubCatalogueFeed { Snapshot = CatalogueSnapshot.Unavailable };
        await using var harness = Harness(feed, seed: true);
        using var client = harness.Client();
        await PublicContent.PublishAsync(client, PublicContent.Guide("a-guide", "nimcha"));
        await PublicContent.PublishAsync(client, PublicContent.Story("a-story", "nimcha"));

        using var catalogue = await client.GetAsync("/api/blog/export/catalogue.zip");
        using var wear = await client.GetAsync("/api/blog/export/wear.zip");
        using var site = await client.GetAsync("/api/blog/export/site.zip");
        using var atlas = await client.GetAsync("/api/blog/export/atlas.zip");

        catalogue.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        wear.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        site.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (site.Content.Headers.ContentType?.MediaType).Should().Be("application/problem+json");
        atlas.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static BlogHarness Harness(StubCatalogueFeed feed, bool seed = false)
    {
        return new BlogHarness(
            seed: seed,
            services: services => services.Replace(ServiceDescriptor.Singleton<ICatalogueFeed>(feed)));
    }

    private sealed class RefusingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
