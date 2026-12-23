using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;

namespace OcharoBlog.Tests.E2E;

public sealed class PublicMediaTests
{
    [Fact]
    public async Task Preview_ShouldAnswerEachWidthACopyExistsIn_WhenAPublishedStoryShowsTheImage()
    {
        await using var harness = new BlogHarness();
        using var owner = harness.Client();
        using var anonymous = harness.Anonymous();
        var cover = await PublicContent.UploadAsync(owner, PublicContent.Photograph(2000, 1000));
        await PublicContent.PublishAsync(owner, PublicContent.Textile("a-panel", cover));

        var widest = await WidthAsync(anonymous, $"/media/{cover}/preview");
        var narrow = await WidthAsync(anonymous, $"/media/{cover}/preview/480");
        var again = await WidthAsync(anonymous, $"/media/{cover}/preview/480");
        var middle = await WidthAsync(anonymous, $"/media/{cover}/preview/900");
        using var unknown = await anonymous.GetAsync($"/media/{cover}/preview/481");

        widest.Should().Be(1400);
        narrow.Should().Be(480);
        again.Should().Be(480);
        middle.Should().Be(900);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Original_ShouldNeedASession_WhenAPublishedStoryShowsTheImage()
    {
        await using var harness = new BlogHarness();
        using var owner = harness.Client();
        using var anonymous = harness.Anonymous();
        var bytes = BlogHarness.Png(180);
        var cover = await PublicContent.UploadAsync(owner, bytes);
        await PublicContent.PublishAsync(owner, PublicContent.Textile("a-panel", cover));

        using var hidden = await anonymous.GetAsync($"/media/{cover}");
        var member = await owner.GetByteArrayAsync($"/media/{cover}");

        hidden.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        member.Should().Equal(bytes);
    }

    [Fact]
    public async Task Preview_ShouldCloseAgain_WhenTheStoryIsUnpublished()
    {
        await using var harness = new BlogHarness();
        using var owner = harness.Client();
        using var anonymous = harness.Anonymous();
        var cover = await PublicContent.UploadAsync(owner, BlogHarness.Png(180));
        await PublicContent.PublishAsync(owner, PublicContent.Textile("a-panel", cover));
        var found = await owner.GetFromJsonAsync<JsonElement>("/api/blog/articles?q=a-panel");
        var id = found[0].GetProperty("id").GetString();

        using var shown = await anonymous.GetAsync($"/media/{cover}/preview/480");
        using var withdrawn =
            await owner.PostAsJsonAsync($"/api/blog/articles/{id}/unpublish", new { expectedRevision = 2 });
        using var hidden = await anonymous.GetAsync($"/media/{cover}/preview/480");

        shown.StatusCode.Should().Be(HttpStatusCode.OK);
        withdrawn.IsSuccessStatusCode.Should().BeTrue(await withdrawn.Content.ReadAsStringAsync());
        hidden.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Upload_ShouldNameTheRealLimit_WhenTheImageIsTooLarge()
    {
        await using var host = EditorialHost.Create(
            new Dictionary<string, string?> { ["Blog:MaximumImageBytes"] = "2097152" });
        using var owner = EditorialSignIn.Client(host.Factory, EditorialSignIn.Owner);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(new byte[2_097_153]), "file", "large.png");

        using var refused = await owner.PostAsync("/api/blog/media", form);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();

        refused.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        problem.GetProperty("detail").GetString().Should().Be("Choose a non-empty image up to 2 MiB.");
    }

    private static async Task<int> WidthAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        response.StatusCode.Should().Be(HttpStatusCode.OK, path);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("image/webp");
        (response.Headers.CacheControl?.NoStore).Should().BeTrue();
        using var codec = SKCodec.Create(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        return codec.Info.Width;
    }
}
