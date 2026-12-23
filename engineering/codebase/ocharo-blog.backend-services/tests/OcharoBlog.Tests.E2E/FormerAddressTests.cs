using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using OcharoBlog.Api.Blog.Requests;

namespace OcharoBlog.Tests.E2E;

public sealed class FormerAddressTests
{
    [Fact]
    public async Task FormerAddress_ShouldRedirectToTheCurrentOne_WhenAPublishedStoryWasRenamed()
    {
        await using var harness = new BlogHarness();
        using var owner = harness.Client();
        using var anonymous = harness.Anonymous();
        var cover = await PublicContent.UploadAsync(owner, BlogHarness.Png(180));
        await RenameAsync(owner, PublicContent.Story("first-story"), "second-story");
        await RenameAsync(owner, PublicContent.Story("first-uzbek") with { Language = "uz" }, "second-uzbek");
        await RenameAsync(owner, PublicContent.Textile("first-panel", cover), "second-panel");
        await RenameAsync(owner, PublicContent.Guide("first-guide"), "second-guide");

        (await LocationAsync(anonymous, "/journal/first-story/")).Should().Be("/journal/second-story/");
        (await LocationAsync(anonymous, "/uz/journal/first-uzbek/")).Should().Be("/uz/journal/second-uzbek/");
        (await LocationAsync(anonymous, "/atlas/textiles/first-panel/")).Should().Be("/atlas/textiles/second-panel/");
        (await LocationAsync(anonymous, "/wear/guides/first-guide/")).Should().Be("/wear/guides/second-guide/");
        // A link that never matched the story's own app still ends at the story.
        (await LocationAsync(anonymous, "/journal/first-guide/")).Should().Be("/wear/guides/second-guide/");
    }

    [Theory]
    [InlineData("blog", "/journal/")]
    [InlineData("atlas", "/atlas/textiles/")]
    [InlineData("wear", "/wear/guides/")]
    public async Task FormerAddress_ShouldLeadBack_WhenTheStoryTakesItsOldAddressAgain(string app, string folder)
    {
        await using var harness = new BlogHarness();
        using var owner = harness.Client();
        using var anonymous = harness.Anonymous();
        var cover = await PublicContent.UploadAsync(owner, BlogHarness.Png(180));
        var story = app switch
        {
            "atlas" => PublicContent.Textile("first", cover),
            "wear" => PublicContent.Guide("first"),
            _ => PublicContent.Story("first"),
        };
        var id = await RenameAsync(owner, story, "second");
        var left = await LocationAsync(anonymous, folder + "first/");
        await SaveAsync(owner, id, story, 3);

        var back = await LocationAsync(anonymous, folder + "second/");
        using var current = await anonymous.GetAsync(folder + "first/");

        left.Should().Be(folder + "second/");
        back.Should().Be(folder + "first/");
        current.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task FormerAddress_ShouldAnswer404_WhenTheStoryIsNotPublished()
    {
        await using var harness = new BlogHarness();
        using var owner = harness.Client();
        using var anonymous = harness.Anonymous();
        using var created = await owner.PostAsJsonAsync("/api/blog/articles", PublicContent.Story("first-draft"));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
        await SaveAsync(owner, id, PublicContent.Story("second-draft"), 1);

        using var response = await anonymous.GetAsync("/journal/first-draft/");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<string> RenameAsync(HttpClient client, CreateUpdateArticleApiRequest story, string slug)
    {
        using var created = await client.PostAsJsonAsync("/api/blog/articles", story);
        var body = await created.Content.ReadAsStringAsync();
        created.IsSuccessStatusCode.Should().BeTrue(body);
        var id = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetString()!;
        await PublicContent.PublishAsync(client, id);
        await SaveAsync(client, id, story with { Slug = slug }, 2);
        return id;
    }

    private static async Task SaveAsync(HttpClient client, string id, CreateUpdateArticleApiRequest story, int revision)
    {
        using var saved =
            await client.PutAsJsonAsync($"/api/blog/articles/{id}", story with { ExpectedRevision = revision });
        saved.IsSuccessStatusCode.Should().BeTrue(await saved.Content.ReadAsStringAsync());
    }

    /// <summary>Follows no redirect, and expects one a browser asks about again: a 301 is else kept for good.</summary>
    private static async Task<string?> LocationAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        response.StatusCode.Should().Be(HttpStatusCode.MovedPermanently, path);
        (response.Headers.CacheControl?.ToString()).Should().Be("no-cache", path);
        return response.Headers.Location?.OriginalString;
    }
}
