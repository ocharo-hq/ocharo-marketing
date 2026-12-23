using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

public sealed class PublicCachingTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/journal/the-nimcha-in-a-new-light/")]
    [InlineData("/feed.xml")]
    [InlineData("/atlas/")]
    [InlineData("/wear/")]
    public async Task Page_ShouldAnswer304_WhenTheVisitorHoldsTheCurrentOne(string path)
    {
        await using var harness = new BlogHarness();
        using var client = harness.Anonymous();

        using var first = await client.GetAsync(path);
        using var ask = new HttpRequestMessage(HttpMethod.Get, path);
        ask.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        using var second = await client.SendAsync(ask);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        (first.Headers.CacheControl?.NoCache).Should().BeTrue();
        second.StatusCode.Should().Be(HttpStatusCode.NotModified);
        (await second.Content.ReadAsByteArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Page_ShouldAnswerItsNewText_WhenItChangedSinceTheVisitorHeldIt()
    {
        await using var harness = new BlogHarness();
        using var owner = harness.Client();
        using var anonymous = harness.Anonymous();
        using var first = await anonymous.GetAsync("/journal/");
        await PublicContent.PublishAsync(owner, PublicContent.Story("a-new-story"));

        using var ask = new HttpRequestMessage(HttpMethod.Get, "/journal/");
        ask.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var second = await anonymous.SendAsync(ask);

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await second.Content.ReadAsStringAsync()).Should().Contain("/journal/a-new-story/");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/atlas/")]
    [InlineData("/wear/")]
    [InlineData("/catalogue/")]
    public async Task Asset_ShouldBeKeptForAYear_WhenItsAddressNamesItsVersion(string page)
    {
        await using var harness = Harness();
        using var client = harness.Anonymous();
        var html = await client.GetStringAsync(page);
        var assets = Regex.Matches(html, "(?:href|src)=\"(?<path>/[^\"]*(?:site|boot-splash)\\.(?:css|js)[^\"]*)\"")
            .Select(match => match.Groups["path"].Value)
            .ToList();

        assets.Should().HaveCountGreaterThanOrEqualTo(2).And.OnlyContain(path => path.Contains("?v="));
        foreach (var path in assets)
        {
            using var versioned = await client.GetAsync(path);
            using var plain = await client.GetAsync(path.Split('?')[0]);
            using var stale = await client.GetAsync(path.Split('?')[0] + "?v=0123456789ab");

            versioned.StatusCode.Should().Be(HttpStatusCode.OK, path);
            (versioned.Headers.CacheControl?.ToString()).Should().Be("public, max-age=31536000, immutable");
            (plain.Headers.CacheControl?.ToString()).Should().Be("no-cache");
            (stale.Headers.CacheControl?.ToString()).Should().Be("no-cache");
        }
    }

    [Fact]
    public async Task CataloguePage_ShouldBeKeptNowhere_WhenServed()
    {
        await using var harness = Harness();
        using var client = harness.Anonymous();

        using var home = await client.GetAsync("/catalogue/");
        using var piece = await client.GetAsync("/catalogue/pieces/nimcha/");

        (home.Headers.CacheControl?.NoStore).Should().BeTrue();
        (piece.Headers.CacheControl?.NoStore).Should().BeTrue();
    }

    private static BlogHarness Harness()
    {
        var feed = new StubCatalogueFeed(StubCatalogueFeed.Nimcha);
        return new BlogHarness(
            services: services => services.Replace(ServiceDescriptor.Singleton<ICatalogueFeed>(feed)));
    }
}
