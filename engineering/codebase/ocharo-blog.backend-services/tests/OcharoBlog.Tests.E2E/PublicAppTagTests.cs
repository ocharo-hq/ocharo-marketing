using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;

namespace OcharoBlog.Tests.E2E;

public sealed partial class PublicAppTagTests
{
    [Fact]
    public async Task InternalLinks_ShouldAllAnswer_WhenPagesCarryTagsOfEveryAxis()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        await PublishTaggedAsync(client);

        var pages = new[]
        {
            "/atlas/",
            "/atlas/gallery/",
            "/atlas/textiles/a-panel/",
            "/wear/",
            "/wear/guides/a-guide/",
        };
        var links = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in pages)
        {
            var html = await client.GetStringAsync(page);
            links.UnionWith(InternalLink().Matches(html).Select(m => WebUtility.HtmlDecode(m.Groups["path"].Value)));
        }

        links.Should().Contain("/atlas/places/bukhara/").And.Contain("/wear/occasions/everyday/");
        foreach (var link in links)
        {
            using var response = await client.GetAsync(link);
            response.StatusCode.Should().Be(HttpStatusCode.OK, link);
        }
    }

    [Fact]
    public async Task Tag_ShouldBePrintedAsText_WhenItsAppHasNoPageForTheAxis()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        await PublishTaggedAsync(client);

        var guide = await client.GetStringAsync("/wear/guides/a-guide/");
        var panel = await client.GetStringAsync("/atlas/textiles/a-panel/");

        guide.Should().Contain("<span class=\"tag\">Samarkand</span>");
        panel.Should().Contain("<span class=\"tag\">Wedding</span>");
    }

    [Theory]
    [InlineData("/atlas/places/bukhara/", HttpStatusCode.OK)]
    [InlineData("/atlas/places/nowhere/", HttpStatusCode.NotFound)]
    [InlineData("/atlas/occasions/wedding/", HttpStatusCode.NotFound)]
    [InlineData("/wear/occasions/everyday/", HttpStatusCode.OK)]
    [InlineData("/wear/occasions/never/", HttpStatusCode.NotFound)]
    [InlineData("/wear/places/samarkand/", HttpStatusCode.NotFound)]
    public async Task TagPage_ShouldExistOnlyWhileItListsSomething_WhenAsked(string path, HttpStatusCode expected)
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        await PublishTaggedAsync(client);

        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Export_ShouldHoldTheTagPagesItsLinksName_WhenExported()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        await PublishTaggedAsync(client);

        var bytes = await client.GetByteArrayAsync("/api/blog/export/atlas.zip");
        using var zip = new ZipArchive(new MemoryStream(bytes));

        zip.GetEntry("atlas/places/bukhara/index.html").Should().NotBeNull();
        zip.GetEntry("atlas/techniques/ikat/index.html").Should().NotBeNull();
        zip.GetEntry("atlas/occasions/wedding/index.html").Should().BeNull();
    }

    private static async Task PublishTaggedAsync(HttpClient client)
    {
        var cover = await PublicContent.UploadAsync(client, BlogHarness.Png(180));
        await PublicContent.PublishAsync(client, PublicContent.Textile("a-panel", cover));
        await PublicContent.PublishAsync(client, PublicContent.Guide("a-guide") with { Places = ["Samarkand"] });
    }

    [GeneratedRegex("""<a [^>]*href="(?<path>/[^"#?]*)""")]
    private static partial Regex InternalLink();
}
