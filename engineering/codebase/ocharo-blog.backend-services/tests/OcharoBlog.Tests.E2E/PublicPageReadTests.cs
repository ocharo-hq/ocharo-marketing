using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

public sealed class PublicPageReadTests
{
    [Theory]
    [InlineData("/site.css")]
    [InlineData("/boot-splash.css")]
    [InlineData("/robots.txt")]
    public async Task StaticText_ShouldNotAskBrand_WhenServed(string path)
    {
        var brand = new StubBrandKit();
        await using var harness = Harness(new StubCatalogueFeed(), brand);
        using var client = harness.Anonymous();

        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        brand.Reads.Should().Be(0);
    }

    [Fact]
    public async Task JournalMiss_ShouldBuildThePageOnce_WhenNoStoryAnswers()
    {
        var brand = new StubBrandKit();
        await using var harness = Harness(new StubCatalogueFeed(), brand);
        using var client = harness.Anonymous();

        using var response = await client.GetAsync("/journal/missing/");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        brand.Reads.Should().Be(1);
    }

    [Theory]
    [InlineData("/atlas/missing/")]
    [InlineData("/atlas/places/nowhere/")]
    [InlineData("/wear/guides/missing/")]
    [InlineData("/catalogue/missing/")]
    [InlineData("/catalogue/pieces/missing/")]
    [InlineData("/catalogue/editions/missing/")]
    [InlineData("/catalogue/collections/missing/pages/cover/")]
    public async Task AppMiss_ShouldBuildOnlyTheNotFoundPage_WhenNoPageAnswers(string path)
    {
        var brand = new StubBrandKit();
        await using var harness = Harness(new StubCatalogueFeed(StubCatalogueFeed.Nimcha), brand);
        using var client = harness.Anonymous();

        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Page not found");
        brand.Reads.Should().Be(1);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/journal/the-nimcha-in-a-new-light/")]
    [InlineData("/atlas/about/")]
    [InlineData("/wear/")]
    public async Task Page_ShouldNotAskTheCatalogue_WhenItShowsNoPiece(string path)
    {
        var feed = new StubCatalogueFeed(StubCatalogueFeed.Nimcha);
        await using var harness = Harness(feed, new StubBrandKit());
        using var client = harness.Anonymous();

        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        feed.FreshReads.Should().BeEmpty();
        feed.RecentReads.Should().BeEmpty();
    }

    [Fact]
    public async Task Story_ShouldAskForItsPiecesInItsOwnLanguage_WhenItIsRussian()
    {
        var feed = new StubCatalogueFeed(StubCatalogueFeed.Nimcha);
        await using var harness = Harness(feed, new StubBrandKit());
        using var client = harness.Client();
        await PublicContent.PublishAsync(
            client,
            PublicContent.Story("a-russian-story", "nimcha") with { Language = "ru" });

        var story = await client.GetStringAsync("/ru/journal/a-russian-story/");

        story.Should().Contain("piece-card");
        feed.RecentReads.Should().Equal("ru");
        feed.FreshReads.Should().BeEmpty();
    }

    [Fact]
    public async Task Page_ShouldKeepTheSettingsLogo_WhenTheBrandLogoIsRefused()
    {
        var refused = "not an image"u8.ToArray();
        var refusedSha = Convert.ToHexStringLower(SHA256.HashData(refused));
        var kit = new BrandSnapshot(4, refusedSha, "https://brand.example.test/logo", []);
        var brand = new StubBrandKit(kit, refused);
        await using var harness = Harness(new StubCatalogueFeed(), brand);
        using var client = harness.Anonymous();
        var settingsLogo = Convert.ToHexStringLower(SHA256.HashData(BlogHarness.Png(40)));

        var home = await client.GetStringAsync("/");
        using var atlas = await client.GetAsync("/atlas/");

        home.Should().Contain($"/media/{settingsLogo}/preview").And.NotContain(refusedSha);
        atlas.StatusCode.Should().Be(HttpStatusCode.OK);
        brand.Downloads.Should().Be(1);
    }

    private static BlogHarness Harness(StubCatalogueFeed feed, StubBrandKit brand)
    {
        return new BlogHarness(services: services =>
        {
            services.Replace(ServiceDescriptor.Singleton<ICatalogueFeed>(feed));
            services.Replace(ServiceDescriptor.Singleton<IBrandKit>(brand));
        });
    }
}
