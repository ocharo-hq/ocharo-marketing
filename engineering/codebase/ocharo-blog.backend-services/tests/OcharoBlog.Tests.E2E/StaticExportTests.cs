using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

public sealed partial class StaticExportTests
{
    private const string Address = PublicContent.Address;

    [Theory]
    [InlineData("site", "")]
    [InlineData("atlas", "atlas/")]
    [InlineData("wear", "wear/")]
    [InlineData("catalogue", "catalogue/")]
    public async Task Export_ShouldHoldEveryFileItsOwnPagesName_WhenExported(string export, string folder)
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishAsync(client);

        using var zip = await ExportAsync(client, export);
        var names = zip.Entries.Select(entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
        var named = zip.Entries.Where(entry => entry.FullName.EndsWith(".html", StringComparison.Ordinal))
            .SelectMany(entry => Addresses(Read(entry)))
            .Where(path => IsOwn(path, folder))
            .Select(path => path.EndsWith('/') ? path[1..] + "index.html" : path[1..])
            .Distinct()
            .ToList();

        names.Should().Contain(["index.html", "404.html", "robots.txt", "sitemap.xml", "publication.json"]);
        named.Should().NotBeEmpty();
        named.Should().OnlyContain(name => names.Contains(name));
        Read(zip.GetEntry("404.html")!).Should().Contain("not found").And.Contain("noindex");
        Read(zip.GetEntry("robots.txt")!).Should().Contain($"Sitemap: {Address}/sitemap.xml");
        JsonDocument.Parse(Read(zip.GetEntry("publication.json")!)).RootElement.GetProperty("baseUrl").GetString()
            .Should().Be(Address);
    }

    [Theory]
    [InlineData("atlas", "/atlas/textiles/a-panel/", "/wear/")]
    [InlineData("wear", "/wear/guides/a-guide/", "/atlas/")]
    public async Task Export_ShouldListItsOwnPagesOnly_WhenItIsOneApp(string export, string own, string foreign)
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishAsync(client);

        using var zip = await ExportAsync(client, export);
        var sitemap = Read(zip.GetEntry("sitemap.xml")!);

        sitemap.Should().Contain($"<loc>{Address}{own}</loc>").And.NotContain(Address + foreign);
        zip.GetEntry($"{export}/feed.xml").Should().NotBeNull();
    }

    [Fact]
    public async Task CatalogueExport_ShouldLinkTheLiveForm_WhenTheSiteHasAnAddress()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        using var before = await ExportAsync(client, "catalogue");
        await PublicContent.SetAddressAsync(client);
        using var after = await ExportAsync(client, "catalogue");

        var unplaced = Read(before.GetEntry("catalogue/pieces/nimcha/index.html")!);
        var placed = Read(after.GetEntry("catalogue/pieces/nimcha/index.html")!);

        unplaced.Should().NotContain("<form class=\"enquiry-form\"").And.NotContain("data-live-enquiry");
        placed.Should().NotContain("<form class=\"enquiry-form\"").And.NotContain("/api/public/inquiries");
        placed.Should().Contain(
            $"data-live-enquiry href=\"{Address}/catalogue/pieces/nimcha/?locale=en#enquiry\"");
    }

    [Fact]
    public async Task Export_ShouldHoldTheNarrowerCopies_WhenAPageNamesThem()
    {
        await using var harness = Harness();
        using var client = harness.Client();
        await PublishAsync(client);

        using var zip = await ExportAsync(client, "atlas");
        var gallery = Read(zip.GetEntry("atlas/gallery/index.html")!);
        var narrow = NarrowCopy().Match(gallery);

        narrow.Success.Should().BeTrue();
        zip.GetEntry(narrow.Groups["path"].Value).Should().NotBeNull();
    }

    private static bool IsOwn(string path, string folder)
    {
        // The other apps' pages are linked, never carried; build-public.py points those links at their hosts.
        return folder.Length == 0
            ? !Regex.IsMatch(path, "^/(atlas|wear|catalogue)/")
            : path.StartsWith("/" + folder, StringComparison.Ordinal)
                || path.StartsWith("/media/", StringComparison.Ordinal);
    }

    private static IEnumerable<string> Addresses(string html)
    {
        var single = Attribute().Matches(html).Select(match => match.Groups["url"].Value);
        var sets = SourceSet().Matches(html)
            .SelectMany(match => match.Groups["set"].Value.Split(','))
            .Select(part => part.Trim().Split(' ')[0]);
        return single.Concat(sets)
            .Select(WebUtility.HtmlDecode)
            .OfType<string>()
            .Where(url => url.StartsWith('/'))
            .Select(url => url.Split('?', '#')[0]);
    }

    private static async Task<ZipArchive> ExportAsync(HttpClient client, string export)
    {
        return new ZipArchive(new MemoryStream(await client.GetByteArrayAsync($"/api/blog/export/{export}.zip")));
    }

    private static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    private static async Task PublishAsync(HttpClient client)
    {
        await PublicContent.SetAddressAsync(client, isIndexed: true);
        var cover = await PublicContent.UploadAsync(client, PublicContent.Photograph(2000, 1000));
        await PublicContent.PublishAsync(client, PublicContent.Textile("a-panel", cover));
        await PublicContent.PublishAsync(client, PublicContent.Guide("a-guide"));
    }

    private static BlogHarness Harness()
    {
        var feed = new StubCatalogueFeed(StubCatalogueFeed.Nimcha);
        return new BlogHarness(
            services: services => services.Replace(ServiceDescriptor.Singleton<ICatalogueFeed>(feed)));
    }

    [GeneratedRegex("(?:href|src|action)=\"(?<url>[^\"]*)\"")]
    private static partial Regex Attribute();

    [GeneratedRegex("srcset=\"(?<set>[^\"]*)\"")]
    private static partial Regex SourceSet();

    [GeneratedRegex("srcset=\"/(?<path>media/[0-9a-f]{64}-480\\.webp) 480w")]
    private static partial Regex NarrowCopy();
}
