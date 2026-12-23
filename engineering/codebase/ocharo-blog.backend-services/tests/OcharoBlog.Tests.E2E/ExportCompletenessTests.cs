using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

public sealed class ExportCompletenessTests
{
    [Fact]
    public async Task SiteExport_ShouldBeRefusedNamingTheImage_WhenAStoredImageIsGone()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var cover = await PublicContent.UploadAsync(client, BlogHarness.Png(180));
        await PublicContent.PublishAsync(client, PublicContent.Textile("a-panel", cover));
        var logo = Convert.ToHexStringLower(SHA256.HashData(BlogHarness.Png(40)));

        DeleteImage(harness, logo);
        DeleteImage(harness, cover);
        using var site = await client.GetAsync("/api/blog/export/site.zip");
        using var atlas = await client.GetAsync("/api/blog/export/atlas.zip");

        site.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await DetailAsync(site)).Should().Contain(logo);
        atlas.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await DetailAsync(atlas)).Should().Contain(cover);
    }

    [Fact]
    public async Task SiteExport_ShouldBeRefusedNamingThePiece_WhenItsPhotographCannotBeDownloaded()
    {
        const string Photograph = "https://catalogue.example.test/nimcha.webp";
        var piece = StubCatalogueFeed.Nimcha with { ImageUrl = Photograph, PreviewUrl = Photograph };
        await using var harness = Harness(new StubCatalogueFeed(piece));
        using var client = harness.Client();
        await PublicContent.PublishAsync(client, PublicContent.Story("a-story", "nimcha"));

        using var site = await client.GetAsync("/api/blog/export/site.zip");

        site.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await DetailAsync(site)).Should().Contain("nimcha");
    }

    [Fact]
    public async Task CatalogueExport_ShouldLeaveOutTheEnquiryForm_WhenTheLivePageHasIt()
    {
        await using var harness = Harness(new StubCatalogueFeed(StubCatalogueFeed.Nimcha));
        using var client = harness.Client();

        var live = await client.GetStringAsync("/catalogue/pieces/nimcha/");
        var bytes = await client.GetByteArrayAsync("/api/blog/export/catalogue.zip");
        using var zip = new ZipArchive(new MemoryStream(bytes));
        using var reader = new StreamReader(zip.GetEntry("catalogue/pieces/nimcha/index.html")!.Open());
        var exported = await reader.ReadToEndAsync();

        live.Should().Contain("data-inquiry").And.Contain("data-copy");
        exported.Should().NotContain("data-inquiry").And.Contain("data-copy");
    }

    /// <summary>Deletes an image with its copies: a lost copy alone is made again from the original.</summary>
    private static void DeleteImage(BlogHarness harness, string sha)
    {
        var files = Directory.GetFiles(
            Path.Combine(harness.Root, "data", "blobs"),
            sha + "*",
            SearchOption.AllDirectories);
        files.Length.Should().BeGreaterThanOrEqualTo(2);
        foreach (var file in files) File.Delete(file);
    }

    private static async Task<string?> DetailAsync(HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
    }

    private static BlogHarness Harness(StubCatalogueFeed feed)
    {
        return new BlogHarness(
            services: services => services.Replace(ServiceDescriptor.Singleton<ICatalogueFeed>(feed)));
    }
}
