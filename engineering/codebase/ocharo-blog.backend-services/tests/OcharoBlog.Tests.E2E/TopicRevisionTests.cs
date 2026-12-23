using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OcharoBlog.Tests.E2E;

/// <summary>The topic routes carry a revision, and a save sends back the one it read.</summary>
public sealed class TopicRevisionTests
{
    [Fact]
    public async Task SaveTopic_ShouldNeedTheRevisionTheListReturned_WhenTheTopicExists()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var style = await StyleAsync(client);
        var revision = style.GetProperty("revision").GetInt32();

        using var unnamed = await SaveAsync(client, style, null);
        using var saved = await SaveAsync(client, style, revision);
        using var stale = await SaveAsync(client, style, revision);
        var answer = await saved.Content.ReadFromJsonAsync<JsonElement>();
        var after = await StyleAsync(client);

        unnamed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        answer.GetProperty("key").GetString().Should().Be("style");
        answer.GetProperty("revision").GetInt32().Should().Be(revision + 1);
        after.GetProperty("name").GetString().Should().Be("Renamed");
        after.GetProperty("revision").GetInt32().Should().Be(revision + 1);
    }

    [Fact]
    public async Task SaveTopic_ShouldCreateItAtRevisionOne_WhenZeroIsSentForANewKey()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();

        using var created = await client.PutAsJsonAsync(
            "/api/blog/topics/seasonal",
            new { name = "Seasonal", @short = "Season", description = "", sortOrder = 9, expectedRevision = 0 });
        var answer = await created.Content.ReadFromJsonAsync<JsonElement>();

        created.StatusCode.Should().Be(HttpStatusCode.OK);
        answer.GetProperty("revision").GetInt32().Should().Be(1);
    }

    private static async Task<JsonElement> StyleAsync(HttpClient client)
    {
        var topics = await client.GetFromJsonAsync<JsonElement>("/api/blog/topics");
        return topics.EnumerateArray().Single(topic => topic.GetProperty("key").GetString() == "style");
    }

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, JsonElement topic, int? expectedRevision)
    {
        return client.PutAsJsonAsync("/api/blog/topics/style", new
        {
            name = "Renamed",
            @short = topic.GetProperty("short").GetString(),
            description = topic.GetProperty("description").GetString(),
            sortOrder = topic.GetProperty("sortOrder").GetInt32(),
            expectedRevision,
        });
    }
}
