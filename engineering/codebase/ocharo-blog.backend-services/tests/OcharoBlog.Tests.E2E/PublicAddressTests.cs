using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

public sealed class PublicAddressTests
{
    private const string Alternate = "<link rel=\"alternate\" hreflang=";

    [Fact]
    public async Task SitemapAndAlternates_ShouldBeLeftOut_WhenTheSiteHasNoAddress()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        await PublishUzbekEditionAsync(client);

        using var sitemap = await client.GetAsync("/sitemap.xml");
        var story = await client.GetStringAsync("/journal/let-one-piece-lead/");
        using var zip =
            new ZipArchive(new MemoryStream(await client.GetByteArrayAsync("/api/blog/export/site.zip")));

        sitemap.StatusCode.Should().Be(HttpStatusCode.NotFound);
        story.Should().NotContain(Alternate);
        zip.GetEntry("sitemap.xml").Should().BeNull();
        zip.GetEntry("feed.xml").Should().NotBeNull();
    }

    [Fact]
    public async Task SitemapAndAlternates_ShouldBeAbsolute_WhenTheSiteHasAnAddress()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        await PublishUzbekEditionAsync(client);
        await PublicContent.SetAddressAsync(client);

        var sitemap = XDocument.Parse(await client.GetStringAsync("/sitemap.xml"));
        var story = await client.GetStringAsync("/journal/let-one-piece-lead/");

        sitemap.Descendants().Where(e => e.Name.LocalName == "loc")
            .Should()
            .NotBeEmpty()
            .And.OnlyContain(e => e.Value.StartsWith(PublicContent.Address + "/"));
        story.Should()
            .Contain($"{Alternate}\"uz\" href=\"{PublicContent.Address}/uz/journal/let-one-piece-lead-uz/\">");
    }

    [Fact]
    public async Task CatalogueAlternates_ShouldNameEveryReleasedLanguage_WhenThePageExistsInEach()
    {
        var feed = new StubCatalogueFeed
        {
            Snapshot = new CatalogueSnapshot([StubCatalogueFeed.Nimcha], AvailableLocales: ["en", "ru"]),
        };
        await using var harness = new BlogHarness(
            services: services => services.Replace(ServiceDescriptor.Singleton<ICatalogueFeed>(feed)));
        using var client = harness.Client();
        await PublicContent.SetAddressAsync(client);

        var home = await client.GetStringAsync("/catalogue/");

        home.Should().Contain($"{Alternate}\"en\" href=\"{PublicContent.Address}/catalogue/?locale=en\">");
        home.Should().Contain($"{Alternate}\"ru\" href=\"{PublicContent.Address}/catalogue/?locale=ru\">");
    }

    [Fact]
    public async Task Redirect_ShouldKeepThePathEncoded_WhenItHoldsCyrillic()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Anonymous();

        using var response = await client.GetAsync("/journal/%D1%82?from=feed");

        response.StatusCode.Should().Be(HttpStatusCode.MovedPermanently);
        (response.Headers.Location?.OriginalString).Should().Be("/journal/%D1%82/?from=feed");
    }

    [Fact]
    public async Task Story_ShouldPrintTheTashkentDay_WhenPublishedLateInTheUtcEvening()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        harness.Clock.SetUtcNow(new DateTimeOffset(2026, 9, 28, 21, 30, 0, TimeSpan.Zero));
        await PublicContent.PublishAsync(client, PublicContent.Story("a-late-story"));

        var story = await client.GetStringAsync("/journal/a-late-story/");

        story.Should().Contain("<time datetime=\"2026-09-29\">29 September 2026</time>");
    }

    private static async Task PublishUzbekEditionAsync(HttpClient client)
    {
        var found = await client.GetFromJsonAsync<JsonElement>("/api/blog/articles?q=let-one-piece-lead");
        var id = found[0].GetProperty("id").GetString();
        using var translated =
            await client.PostAsJsonAsync($"/api/blog/articles/{id}/translate", new { language = "uz" });
        var edition = await translated.Content.ReadFromJsonAsync<JsonElement>();
        await PublicContent.PublishAsync(client, edition.GetProperty("id").GetString()!);
    }
}
