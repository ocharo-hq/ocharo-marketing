using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using OcharoMarketing.Tests.E2E.Posts;
using OcharoMarketing.Tests.Support;
using Xunit;
using static OcharoMarketing.Tests.E2E.Core.WriteOperationRig;

namespace OcharoMarketing.Tests.E2E.Core;

/// <summary>Covers what a write leaves in its operation row, and a repeat after its post or image is deleted.</summary>
public sealed class WriteOperationRecordTests
{
    private const string Rows =
        "SELECT COALESCE(string_agg(result_json::text, ' '), '-') FROM marketing.write_operations WHERE type = '{0}'";

    [Theory]
    [InlineData("draft", "draft-create")]
    [InlineData("copy", "draft-duplicate")]
    [InlineData("drafts", "product-drafts-create")]
    [InlineData("story", "story-draft-create")]
    [InlineData("fill", "slot-fill")]
    [InlineData("asset", "asset-upload")]
    [InlineData("card", "card-render")]
    [InlineData("image", "image-generation")]
    public async Task Write_ShouldKeepNoTextOfWhatItMade(string write, string type)
    {
        await using var host = await CreateAsync(new Suggestions());
        using var client = await host.SignedInAsync(MarketingTestIdentity.Member);
        var target = await PrepareAsync(client);

        await PostHost.ReadAsync(await SendAsync(client, write, target, Guid.NewGuid().ToString(), "First"));

        var kept = await TextAsync(host, string.Format(Rows, type));
        kept.Should().NotBe("-");
        foreach (var text in new[] { "First", "Caption", "Nimcha", "Atlas", "spare", "blog.test" })
            kept.Should().NotContainEquivalentOf(text);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("copy")]
    [InlineData("drafts")]
    [InlineData("story")]
    [InlineData("asset")]
    public async Task Repeat_ShouldSayItIsGoneAndMakeNothing_WhenWhatItMadeWasDeleted(string write)
    {
        await using var host = await CreateAsync(new Suggestions());
        using var client = await host.SignedInAsync(MarketingTestIdentity.Member);
        var target = await PrepareAsync(client);
        var id = Guid.NewGuid().ToString();
        var made = await PostHost.ReadAsync(await SendAsync(client, write, target, id, "First"));
        if (made.ValueKind == JsonValueKind.Array) made = made[0];
        var route = $"/api/marketing/{(write == "asset" ? "assets" : "drafts")}/{made.GetProperty("id").GetString()}";
        (await client.DeleteAsync(route)).IsSuccessStatusCode.Should().BeTrue();
        var rows = await CountAsync(host);

        var repeat = await PostHost.ReadAsync(
            await SendAsync(client, write, target, id, "First"), HttpStatusCode.NotFound);

        repeat.GetProperty("detail").GetString().Should().Contain("deleted");
        (await CountAsync(host)).Should().Be(rows);
    }

    [Fact]
    public async Task Repeat_ShouldAnswerThePostAsItWasMade_WhenItChangedSince()
    {
        await using var host = await CreateAsync(new Suggestions());
        using var client = await host.SignedInAsync(MarketingTestIdentity.Member);
        var id = Guid.NewGuid().ToString();
        var made = await PostHost.ReadAsync(await SendAsync(client, "draft", "", id, "First"));
        var route = $"/api/marketing/drafts/{made.GetProperty("id").GetString()}";
        await PostHost.ReadAsync(await client.PutAsync(route, new StringContent(
            """
            {"expectedRevision":1,"title":"Other","productId":"nimcha","presetId":"t02-bone","locale":"en",
             "caption":"Other words","channels":["telegram"]}
            """,
            System.Text.Encoding.UTF8,
            "application/json")));

        var repeat = await PostHost.ReadAsync(await SendAsync(client, "draft", "", id, "First"));

        repeat.GetRawText().Should().Be(made.GetRawText());
    }
}
