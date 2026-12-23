using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

/// <summary>Which languages a catalogue page links to: those whose own release has the page.</summary>
public sealed class CatalogueAlternateTests
{
    private static readonly CatalogueProduct Coat = StubCatalogueFeed.Nimcha with { Id = "coat", Slug = "coat" };

    [Theory]
    [InlineData("/catalogue/pieces/nimcha/", "/catalogue/pieces/nimcha-uz/")]
    [InlineData("/catalogue/collections/woven/", "/catalogue/collections/woven-uz/")]
    [InlineData("/catalogue/collections/woven/pages/opening/", "/catalogue/collections/woven-uz/pages/opening/")]
    [InlineData("/catalogue/editions/edition-en/", "/catalogue/editions/edition-uz/")]
    [InlineData("/catalogue/editions/edition-en/pages/cover/", "/catalogue/editions/edition-uz/pages/cover/")]
    public async Task Page_ShouldNameTheSamePageInEachLanguage_WhenTheReleaseHasIt(string path, string uzbek)
    {
        await using var harness = Harness(new LanguageFeed());
        using var client = harness.Client();
        await PublicContent.SetAddressAsync(client);

        var page = await client.GetStringAsync(path + "?locale=en");

        Alternates(page).Should().Equal(
            ("en", $"{PublicContent.Address}{path}?locale=en"),
            ("uz", $"{PublicContent.Address}{uzbek}?locale=uz"));
        page.Should().Contain($"<a href=\"{uzbek}?locale=uz\" lang=\"uz\">");
    }

    [Theory]
    [InlineData("/catalogue/pieces/coat/", "/catalogue/")]
    [InlineData("/catalogue/collections/woven/pages/english-only/", "/catalogue/collections/woven-uz/")]
    public async Task Page_ShouldLeadToWhatHoldsIt_WhenTheOtherReleaseLacksIt(string path, string switcher)
    {
        await using var harness = Harness(new LanguageFeed());
        using var client = harness.Client();
        await PublicContent.SetAddressAsync(client);

        var page = await client.GetStringAsync(path + "?locale=en");

        Alternates(page).Should().BeEmpty();
        page.Should().Contain($"<a href=\"{switcher}?locale=uz\" lang=\"uz\">");
    }

    [Fact]
    public async Task Page_ShouldStillAnswer_WhenTheOtherReleaseCannotBeRead()
    {
        await using var harness = Harness(new LanguageFeed { Uzbek = CatalogueSnapshot.Unavailable });
        using var client = harness.Client();
        await PublicContent.SetAddressAsync(client);

        var page = await client.GetStringAsync("/catalogue/pieces/nimcha/?locale=en");

        page.Should().Contain("Nimcha");
        Alternates(page).Should().BeEmpty();
        page.Should().Contain("<a href=\"/catalogue/?locale=uz\" lang=\"uz\">");
    }

    [Fact]
    public async Task UnavailablePage_ShouldShowNoLanguages_WhenItKnowsNone()
    {
        await using var harness = Harness(new LanguageFeed { English = CatalogueSnapshot.Unavailable });
        using var client = harness.Anonymous();

        using var response = await client.GetAsync("/catalogue/");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("Catalogue language");
    }

    [Fact]
    public async Task Preview_ShouldNotAskTheOtherLanguages_WhenAnEditorOpensAPiece()
    {
        var feed = new LanguageFeed();
        await using var harness = Harness(feed);
        using var client = harness.Client();

        _ = await client.GetStringAsync("/preview/apps/catalogue/pieces/nimcha/?locale=en");

        feed.RecentReads.Should().Be(0);
    }

    private static BlogHarness Harness(ICatalogueFeed feed) =>
        new(services: services => services.Replace(ServiceDescriptor.Singleton(feed)));

    private static List<(string Language, string Address)> Alternates(string page) =>
        Regex.Matches(page, "<link rel=\"alternate\" hreflang=\"(?<language>[^\"]+)\" href=\"(?<address>[^\"]+)\">")
            .Select(link => (link.Groups["language"].Value, link.Groups["address"].Value))
            .ToList();

    /// <summary>A release whose Uzbek side has other addresses, and lacks a piece and a section.</summary>
    private sealed class LanguageFeed : ICatalogueFeed
    {
        private int recentReads;

        public CatalogueSnapshot Uzbek { get; init; } = Release(
            "uz",
            "-uz",
            [StubCatalogueFeed.Nimcha with { Slug = "nimcha-uz" }],
            ["opening"]);

        public CatalogueSnapshot English { get; init; } =
            Release("en", "", [StubCatalogueFeed.Nimcha, Coat], ["opening", "english-only"]);

        public int RecentReads => recentReads;

        public Task<IReadOnlyList<CatalogueProduct>> GetProductsAsync(CancellationToken ct) =>
            Task.FromResult(Read("en").Products);

        public Task<CatalogueSnapshot> GetCatalogueAsync(CancellationToken ct, string locale = "en") =>
            Task.FromResult(Read(locale));

        public Task<CatalogueSnapshot> GetRecentCatalogueAsync(string locale, CancellationToken ct)
        {
            Interlocked.Increment(ref recentReads);
            return Task.FromResult(Read(locale));
        }

        public Task<byte[]?> DownloadAsync(string url, CancellationToken ct) => Task.FromResult<byte[]?>(null);

        private CatalogueSnapshot Read(string locale) => locale == "uz" ? Uzbek : English;

        private static CatalogueSnapshot Release(
            string locale,
            string suffix,
            IReadOnlyList<CatalogueProduct> pieces,
            string[] sections)
        {
            var edition = new CatalogueEdition(
                $"edition-{locale}", "brand", "design", 1, "The collection", locale, "template", 1,
                BlogHarness.Start, "https://files.example.test/edition.pdf",
                [new("cover", 1, "Cover", 210, 297, ["nimcha"], "https://files.example.test/cover.png",
                    "https://files.example.test/cover.pdf", "https://files.example.test/cover.png")]);
            var web = new CatalogueWeb(
                "linen",
                [.. sections.Select(id => new CatalogueWebPage(id, id, "grid", ["nimcha"]))]);
            return new CatalogueSnapshot(
                pieces,
                edition,
                ["en", "uz"],
                [
                    new("woven", "woven" + suffix, "Woven days", null, locale, BlogHarness.Start,
                        ["en", "uz"], web, null),
                ]);
        }
    }
}
