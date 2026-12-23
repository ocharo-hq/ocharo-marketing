using System.Net;

namespace OcharoBlog.Tests.E2E;

public sealed class PublicHeadTests
{
    [Fact]
    public async Task Head_ShouldAnswerAsGetDoes_WhenAPageExists()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Anonymous();
        var paths = new[]
        {
            "/",
            "/journal/",
            "/journal/the-nimcha-in-a-new-light/",
            "/topics/cloth/",
            "/feed.xml",
            "/robots.txt",
            "/site.css",
            "/atlas/",
            "/atlas/gallery/",
            "/wear/",
            "/catalogue/",
        };

        foreach (var path in paths)
        {
            using var get = await client.GetAsync(path);
            using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, path));

            get.StatusCode.Should().Be(HttpStatusCode.OK, path);
            head.StatusCode.Should().Be(HttpStatusCode.OK, path);
            head.Content.Headers.ContentType.Should().Be(get.Content.Headers.ContentType, path);
        }
    }

    [Theory]
    [InlineData("/journal/missing/")]
    [InlineData("/wear/guides/missing/")]
    public async Task Head_ShouldAnswer404_WhenThePageIsMissing(string path)
    {
        await using var harness = new BlogHarness();
        using var client = harness.Anonymous();

        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, path));

        head.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
