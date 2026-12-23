using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OcharoBlog.Api.Blog.Requests;
using OcharoBlog.Domain.Blog;
using SkiaSharp;

namespace OcharoBlog.Tests.E2E;

/// <summary>Provides the published content and settings the public page tests read.</summary>
internal static class PublicContent
{
    /// <summary>Holds the address the tests give the site.</summary>
    public const string Address = "https://blog.example.test";

    /// <summary>Creates the body of a publishable story.</summary>
    /// <param name="slug">The story's address segment.</param>
    /// <param name="productIds">The pieces the story names.</param>
    /// <returns>The body, for the test to vary.</returns>
    public static CreateUpdateArticleApiRequest Story(string slug, params string[] productIds)
    {
        return new CreateUpdateArticleApiRequest
        {
            Slug = slug,
            Topic = "style",
            Title = "A considered occasion",
            Excerpt = "A short read.",
            Intro = "Start here.",
            Sections = [new ArticleSection("Try this", ["Try it with what you own."], null, null)],
            Sources = [new ArticleSource("A record", "https://museum.example.test/record", "The facts")],
            ProductIds = productIds,
        };
    }

    /// <summary>Creates the body of a publishable Wear guide.</summary>
    /// <param name="slug">The guide's address segment.</param>
    /// <param name="productIds">The pieces the guide names.</param>
    /// <returns>The body, for the test to vary.</returns>
    public static CreateUpdateArticleApiRequest Guide(string slug, params string[] productIds)
    {
        return Story(slug, productIds) with { Publication = "wear", Kind = "guide", Occasions = ["Everyday"] };
    }

    /// <summary>Creates the body of a publishable Atlas object.</summary>
    /// <param name="slug">The object's address segment.</param>
    /// <param name="coverSha256">The SHA-256 of its stored photograph.</param>
    /// <returns>The body, for the test to vary.</returns>
    public static CreateUpdateArticleApiRequest Textile(string slug, string coverSha256)
    {
        return Story(slug) with
        {
            Publication = "atlas",
            Kind = "textile",
            Places = ["Bukhara"],
            Techniques = ["Ikat"],
            Motifs = ["Almond"],
            Occasions = ["Wedding"],
            Textile = new TextileDetails(
                "T-1", "Test collection", "Bukhara", "19th century", "Silk", "Ikat", null, null, null),
            ImageProvenance = new ImageProvenance(
                "photograph", "Test museum", "Public domain", "https://museum.example.test/record"),
            Cover = new ArticleCover(coverSha256, "A silk panel", "The whole panel", null),
        };
    }

    /// <summary>Creates a story and publishes it.</summary>
    /// <param name="client">A client signed in as the owner.</param>
    /// <param name="story">The story's body.</param>
    public static async Task PublishAsync(HttpClient client, CreateUpdateArticleApiRequest story)
    {
        using var created = await client.PostAsJsonAsync("/api/blog/articles", story);
        var body = await created.Content.ReadAsStringAsync();
        created.IsSuccessStatusCode.Should().BeTrue(body);
        var id = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetString();
        await PublishAsync(client, id!);
    }

    /// <summary>Publishes a draft no one has edited.</summary>
    /// <param name="client">A client signed in as the owner.</param>
    /// <param name="id">The draft's identifier.</param>
    public static async Task PublishAsync(HttpClient client, string id)
    {
        using var published =
            await client.PostAsJsonAsync($"/api/blog/articles/{id}/publish", new { expectedRevision = 1 });
        published.IsSuccessStatusCode.Should().BeTrue(await published.Content.ReadAsStringAsync());
    }

    /// <summary>Creates a PNG of a size, for a page that asks for narrower copies.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    public static byte[] Photograph(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        bitmap.Erase(new SKColor(120, 90, 60, 255));
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    /// <summary>Uploads an image to the media library.</summary>
    /// <param name="client">A client signed in as the owner.</param>
    /// <param name="bytes">The PNG bytes.</param>
    /// <returns>The SHA-256 the library keeps the image under.</returns>
    public static async Task<string> UploadAsync(HttpClient client, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "upload.png");
        using var response = await client.PostAsync("/api/blog/media", form);
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("sha256").GetString()!;
    }

    /// <summary>Gives the site its own address, <see cref="Address"/>.</summary>
    /// <param name="client">A client signed in as the owner.</param>
    /// <param name="isIndexed">Whether search engines may list the site.</param>
    public static async Task SetAddressAsync(HttpClient client, bool isIndexed = false)
    {
        var current = await client.GetFromJsonAsync<JsonElement>("/api/blog/settings");
        var settings =
            JsonSerializer.Deserialize<Dictionary<string, object?>>(current.GetProperty("settings").GetRawText())!;
        settings["baseUrl"] = Address;
        settings["noIndex"] = !isIndexed;
        using var saved = await client.PutAsJsonAsync(
            "/api/blog/settings",
            new { settings, expectedRevision = current.GetProperty("revision").GetInt32() });
        saved.IsSuccessStatusCode.Should().BeTrue(await saved.Content.ReadAsStringAsync());
    }
}
