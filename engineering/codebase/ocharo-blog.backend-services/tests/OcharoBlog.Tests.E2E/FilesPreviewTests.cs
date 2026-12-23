using System.Net;
using System.Net.Http.Json;
using System.Text;
using SkiaSharp;

namespace OcharoBlog.Tests.E2E;

/// <summary>The web copies visitors get of an image WoD Files keeps.</summary>
public sealed class FilesPreviewTests
{
    private const string Place = "41.3111N 69.2797E";

    [Fact]
    public async Task Preview_ShouldBeMadeHereWithoutTheMetadata_WhenFilesMadeNoVariant()
    {
        var files = new TestFiles { MakesVariants = false };
        await using var host = Host(files);
        using var owner = EditorialSignIn.Client(host.Factory, EditorialSignIn.Owner);
        using var anonymous = host.Client();
        var original = PhotographWithPlace();
        var cover = await PublishCoverAsync(owner, original);

        using var first = await anonymous.GetAsync($"/media/{cover}/preview");
        using var second = await anonymous.GetAsync($"/media/{cover}/preview");
        var copy = await first.Content.ReadAsByteArrayAsync();

        Encoding.ASCII.GetString(original).Should().Contain(Place);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        (first.Content.Headers.ContentType?.MediaType).Should().Be("image/webp");
        Encoding.ASCII.GetString(copy).Should().NotContain(Place).And.NotContain("Exif");
        (await second.Content.ReadAsByteArrayAsync()).Should().Equal(copy);
        files.Reads.Should().Be(1);
    }

    [Theory]
    [InlineData("", 1400)]
    [InlineData("/480", 480)]
    [InlineData("/900", 900)]
    public async Task Preview_ShouldLinkTheCopyOfItsWidth_WhenFilesMadeVariants(string width, int expected)
    {
        var files = new TestFiles();
        await using var host = Host(files);
        using var owner = EditorialSignIn.Client(host.Factory, EditorialSignIn.Owner);
        using var anonymous = host.Client();
        var cover = await PublishCoverAsync(owner, PhotographWithPlace());

        using var response = await anonymous.GetAsync($"/media/{cover}/preview{width}");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location.Should().Be(TestFiles.Link(files.Of("editorial").Single().Id, expected));
        files.Reads.Should().Be(0);
    }

    private static async Task<string> PublishCoverAsync(HttpClient owner, byte[] bytes)
    {
        using var topic = await owner.PutAsJsonAsync(
            "/api/blog/topics/style",
            new { name = "Style", @short = "Style", description = "", sortOrder = 0, expectedRevision = 0 });
        topic.EnsureSuccessStatusCode();
        var cover = await PublicContent.UploadAsync(owner, bytes);
        await PublicContent.PublishAsync(owner, PublicContent.Textile("a-panel", cover));
        return cover;
    }

    /// <summary>Creates a JPEG whose Exif block names where it was taken.</summary>
    private static byte[] PhotographWithPlace()
    {
        using var bitmap = new SKBitmap(1600, 1200, SKColorType.Rgba8888, SKAlphaType.Premul);
        bitmap.Erase(new SKColor(120, 90, 60, 255));
        using var image = SKImage.FromBitmap(bitmap);
        var plain = image.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
        // An empty little-endian TIFF directory, then the text a camera would point at.
        byte[] exif = [.. "Exif\0\0II*\0"u8, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, .. Encoding.ASCII.GetBytes(Place)];
        var length = exif.Length + 2;
        return [.. plain[..2], 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. exif, .. plain[2..]];
    }

    private static EditorialHost Host(TestFiles files)
    {
        return EditorialHost.Create(
            new Dictionary<string, string?> { ["Files:BaseUrl"] = TestFiles.Url },
            services: files.Register);
    }
}
