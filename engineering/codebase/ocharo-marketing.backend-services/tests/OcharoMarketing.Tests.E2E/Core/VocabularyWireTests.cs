using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Core;

/// <summary>Covers a closed vocabulary over HTTP: its text both ways, and 400 for anything else.</summary>
public sealed class VocabularyWireTests
{
    private const string Channels = "/api/marketing/operations/channels";

    [Theory]
    [InlineData("0", "instagram")]
    [InlineData("smoke-signal", "instagram")]
    [InlineData("telegram", "instagram")]
    [InlineData("instagram", "smoke-signal")]
    [InlineData("instagram", 0)]
    [InlineData("instagram", null)]
    public async Task SaveChannel_ShouldReturn400AndSaveNothing_WhenTheChannelIsNoTextOfIts(
        string route, object? channel)
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var client = await SignedIn(host.Factory, Owner);

        using var response = await client.PutAsJsonAsync($"{Channels}/{route}", Strategy(channel));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetFromJsonAsync<JsonElement>(Channels)).EnumerateArray()
            .Should().AllSatisfy(item => item.GetProperty("revision").GetInt32().Should().Be(0));
    }

    [Fact]
    public async Task SaveChannel_ShouldAnswerTheSameText_WhenTheChannelIsKnown()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var client = await SignedIn(host.Factory, Owner);

        using var response = await client.PutAsJsonAsync($"{Channels}/telegram", Strategy("telegram"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
        saved.GetProperty("channel").GetString().Should().Be("telegram");
    }

    private static object Strategy(object? channel) => new
    {
        channel, revision = 0, active = false, audience = "", purpose = "", formats = "", pillars = "", owner = "",
        profileUrl = "", weeklyTarget = 0, reviewEveryDays = 7,
    };
}
