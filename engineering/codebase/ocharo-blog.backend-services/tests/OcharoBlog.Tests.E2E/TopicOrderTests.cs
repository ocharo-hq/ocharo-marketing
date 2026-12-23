using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace OcharoBlog.Tests.E2E;

/// <summary>A topic's place in the navigation, when the editor sends none.</summary>
public sealed class TopicOrderTests
{
    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"first\"")]
    [InlineData("1.5")]
    [InlineData("null")]
    [InlineData(null)]
    public async Task SaveTopic_ShouldNameTheOrderInA400_WhenItIsNoWholeNumber(string? order)
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var place = order is null ? "" : $",\"sortOrder\":{order}";
        var body = $$"""{"name":"Seasonal","short":"Season","description":"","expectedRevision":0{{place}}}""";

        using var response = await client.PutAsync(
            "/api/blog/topics/seasonal",
            new StringContent(body, Encoding.UTF8, "application/json"));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        var topics = await client.GetFromJsonAsync<JsonElement>("/api/blog/topics");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.GetProperty("detail").GetString()
            .Should().Be("Give the topic its place in the order, as a whole number.");
        topics.EnumerateArray().Should().NotContain(topic => topic.GetProperty("key").GetString() == "seasonal");
    }
}
