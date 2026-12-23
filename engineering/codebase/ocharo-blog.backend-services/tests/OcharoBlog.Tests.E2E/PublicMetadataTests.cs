using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

public sealed partial class PublicMetadataTests
{
    private const string Address = PublicContent.Address;
    private const string Photograph = "https://platform.example.test/nimcha.webp";

    [Fact]
    public async Task Sitemap_ShouldListEveryAppWithItsLastChange_WhenTheSiteHasAnAddress()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishEverywhereAsync(harness, client);

        var sitemap = XDocument.Parse(await client.GetStringAsync("/sitemap.xml"));
        var pages = sitemap.Root!.Elements().ToDictionary(
            page => page.Elements().Single(part => part.Name.LocalName == "loc").Value,
            page => page.Elements().SingleOrDefault(part => part.Name.LocalName == "lastmod")?.Value);

        pages.Keys.Should().Contain([
            Address + "/",
            Address + "/journal/a-story/",
            Address + "/atlas/",
            Address + "/atlas/textiles/a-panel/",
            Address + "/atlas/places/bukhara/",
            Address + "/wear/",
            Address + "/wear/guides/a-guide/",
            Address + "/catalogue/?locale=en",
            Address + "/catalogue/pieces/nimcha/?locale=en",
        ]);
        pages[Address + "/wear/guides/a-guide/"].Should().StartWith("2026-10-02");
        pages[Address + "/wear/"].Should().StartWith("2026-10-02");
        foreach (var page in pages.Keys)
        {
            using var response = await client.GetAsync(page[Address.Length..]);
            response.StatusCode.Should().Be(HttpStatusCode.OK, page);
        }
    }

    [Theory]
    [InlineData("atlas", "/atlas/textiles/a-panel/", "/wear/")]
    [InlineData("wear", "/wear/guides/a-guide/", "/atlas/")]
    public async Task Feed_ShouldListItsOwnAppOnly_WhenRead(string app, string expected, string foreign)
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishEverywhereAsync(harness, client);

        using var response = await client.GetAsync($"/{app}/feed.xml");
        var text = await response.Content.ReadAsStringAsync();
        var links = XDocument.Parse(text).Descendants("item").Select(item => item.Element("link")!.Value).ToList();
        var home = await client.GetStringAsync($"/{app}/");

        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/rss+xml");
        links.Should().Equal(Address + expected);
        links.Should().NotContain(link => link.StartsWith(Address + foreign, StringComparison.Ordinal));
        home.Should().Contain($"type=\"application/rss+xml\"").And.Contain($"/{app}/feed.xml\"");
    }

    [Fact]
    public async Task Head_ShouldDescribeThePage_WhenItIsShared()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishEverywhereAsync(harness, client);

        var home = Properties(await client.GetStringAsync("/"));
        var guide = Properties(await client.GetStringAsync("/wear/guides/a-guide/"));
        var panel = Properties(await client.GetStringAsync("/atlas/textiles/a-panel/"));
        var piece = Properties(await client.GetStringAsync("/catalogue/pieces/nimcha/"));

        home["og:type"].Should().Be("website");
        home["og:url"].Should().Be(Address + "/");
        home["og:image"].Should().MatchRegex($"^{Regex.Escape(Address)}/media/[0-9a-f]{{64}}/preview$");
        home["og:site_name"].Should().NotBeEmpty();
        home["twitter:card"].Should().Be("summary_large_image");
        guide["og:type"].Should().Be("article");
        panel["og:image"].Should().MatchRegex("/media/[0-9a-f]{64}/preview$");
        piece["og:type"].Should().Be("product");
        piece["og:image"].Should().Be(Photograph);
    }

    [Fact]
    public async Task StructuredData_ShouldNameTheArticleAndTheProduct_WhenTheirPagesAreRead()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishEverywhereAsync(harness, client);

        var story = LinkedData(await client.GetStringAsync("/journal/a-story/"));
        var piece = LinkedData(await client.GetStringAsync("/catalogue/pieces/nimcha/"));

        story.GetProperty("@type").GetString().Should().Be("Article");
        story.GetProperty("headline").GetString().Should().Be("Silk </script> & ikat");
        story.GetProperty("datePublished").GetString().Should().Be("2026-10-02T09:00:00Z");
        piece.GetProperty("@type").GetString().Should().Be("Product");
        piece.GetProperty("name").GetString().Should().Be("Nimcha");
        piece.GetProperty("offers").GetProperty("price").GetString().Should().Be("600000");
        piece.GetProperty("offers").GetProperty("priceCurrency").GetString().Should().Be("UZS");
    }

    [Fact]
    public async Task Alternates_ShouldNameADefault_WhenAPageHasSeveralLanguages()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublicContent.SetAddressAsync(client);
        await PublicContent.PublishAsync(client, PublicContent.Story("a-russian-story") with { Language = "ru" });

        var home = await client.GetStringAsync("/");

        home.Should().Contain($"hreflang=\"ru\" href=\"{Address}/ru/\"");
        home.Should().Contain($"hreflang=\"x-default\" href=\"{Address}/\"");
    }

    [Fact]
    public async Task TagPage_ShouldHaveItsOwnTitle_WhenRead()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishEverywhereAsync(harness, client);

        var gallery = Properties(await client.GetStringAsync("/atlas/gallery/"));
        var place = Properties(await client.GetStringAsync("/atlas/places/bukhara/"));
        var occasion = Properties(await client.GetStringAsync("/wear/occasions/everyday/"));

        place["og:title"].Should().Contain("Bukhara").And.NotBe(gallery["og:title"]);
        place["og:description"].Should().Contain("Bukhara");
        place["og:url"].Should().Be(Address + "/atlas/places/bukhara/");
        occasion["og:title"].Should().Contain("Everyday");
    }

    [Fact]
    public async Task TagPage_ShouldApplyTheOtherFilters_WhenTheAddressNamesThem()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishEverywhereAsync(harness, client);

        var both = await client.GetStringAsync("/atlas/places/bukhara/?motifs=almond");
        var none = await client.GetStringAsync("/atlas/places/bukhara/?motifs=pomegranate");

        both.Should().Contain("1 of 1 objects").And.Contain("<option value=\"almond\" selected>");
        both.Should().Contain("<option value=\"bukhara\" selected>");
        none.Should().Contain("0 of 1 objects");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/atlas/")]
    [InlineData("/wear/")]
    [InlineData("/catalogue/")]
    public async Task Head_ShouldCarryAnIconAndAThemeColour_WhenAPageIsRead(string path)
    {
        await using var harness = Harness();
        using var client = harness.Anonymous();

        var page = await client.GetStringAsync(path);

        page.Should().Contain("<meta name=\"theme-color\"").And.Contain("rel=\"icon\"");
    }

    [Fact]
    public async Task Image_ShouldStateItsSizeAndNarrowerCopies_WhenShown()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishEverywhereAsync(harness, client);

        var panel = await client.GetStringAsync("/atlas/textiles/a-panel/");
        var gallery = await client.GetStringAsync("/atlas/gallery/");
        var piece = await client.GetStringAsync("/catalogue/pieces/nimcha/");

        panel.Should().MatchRegex("<img src=\"/media/[0-9a-f]{64}/preview\"[^>]* width=\"2000\" height=\"1000\"");
        gallery.Should().MatchRegex("srcset=\"/media/[0-9a-f]{64}/preview/480 480w, [^\"]*/preview 1400w\"");
        piece.Should().Contain($"<img src=\"{Photograph}\" alt=\"Nimcha\" width=\"1200\" height=\"1600\">");
    }

    private static BlogHarness Harness()
    {
        var piece = StubCatalogueFeed.Nimcha with
        {
            Images = [new CatalogueImage(Photograph, "Nimcha", null, null, null) { Width = 1200, Height = 1600 }],
            PriceAmount = 600000,
            Currency = "UZS",
        };
        return new BlogHarness(services: services =>
            services.Replace(ServiceDescriptor.Singleton<ICatalogueFeed>(new StubCatalogueFeed(piece))));
    }

    private static async Task PublishEverywhereAsync(BlogHarness harness, HttpClient client)
    {
        await PublicContent.SetAddressAsync(client);
        harness.Clock.SetUtcNow(new DateTimeOffset(2026, 10, 2, 9, 0, 0, TimeSpan.Zero));
        var cover = await PublicContent.UploadAsync(client, PublicContent.Photograph(2000, 1000));
        await PublicContent.PublishAsync(client, PublicContent.Textile("a-panel", cover));
        await PublicContent.PublishAsync(client, PublicContent.Guide("a-guide"));
        await PublicContent.PublishAsync(
            client,
            PublicContent.Story("a-story") with { Title = "Silk </script> & ikat" });
    }

    private static Dictionary<string, string> Properties(string html)
    {
        return Property().Matches(html).ToDictionary(
            match => match.Groups["name"].Value,
            match => WebUtility.HtmlDecode(match.Groups["value"].Value));
    }

    private static JsonElement LinkedData(string html)
    {
        var data = LinkedDataBlock().Match(html);
        data.Success.Should().BeTrue();
        return JsonSerializer.Deserialize<JsonElement>(data.Groups["json"].Value);
    }

    [GeneratedRegex("<meta (?:property|name)=\"(?<name>(?:og|twitter):[^\"]+)\" content=\"(?<value>[^\"]*)\"")]
    private static partial Regex Property();

    [GeneratedRegex("<script type=\"application/ld\\+json\">(?<json>.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex LinkedDataBlock();
}
