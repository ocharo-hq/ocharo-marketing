using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Posts;

/// <summary>A post's title is held once: the list, the search, the card recipe and the revision cannot differ.</summary>
public sealed class CopiedPostTitleTests
{
    private const string Drafts = "/api/marketing/drafts";

    [Fact]
    public async Task Duplicate_ShouldHoldOneTitle_WhenThePostCarriesACardRecipe()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);
        var source = await PostHost.ReadAsync(await client.PostAsJsonAsync(Drafts, new
        {
            operationId = Guid.NewGuid(),
            title = "Summer linen",
            productId = "nimcha",
            presetId = "t02-bone",
            locale = "en",
            caption = "Caption",
            channels = new[] { "telegram" },
            composition = new { title = "Summer linen", subtitle = "Light weave", scale = 1, offsetX = 0, offsetY = 0 },
        }));
        var duplicate = $"{Drafts}/{source.GetProperty("id").GetString()}/duplicate";
        var request = new { operationId = Guid.NewGuid() };

        var copy = await PostHost.ReadAsync(await client.PostAsJsonAsync(duplicate, request));
        var id = copy.GetProperty("id").GetString();
        var found = await client.GetFromJsonAsync<JsonElement>($"{Drafts}?searchText=Copy%20of");
        var firstRevision = await PostHost.ReadAsync(await client.PostAsJsonAsync(duplicate, request));

        var listed = found.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        listed.GetProperty("id").GetString().Should().Be(id);
        foreach (var answer in new[] { copy, listed, firstRevision })
        {
            answer.GetProperty("title").GetString().Should().Be("Copy of Summer linen");
            var recipe = answer.GetProperty("composition");
            recipe.GetProperty("subtitle").GetString().Should().Be("Light weave");
            recipe.TryGetProperty("title", out _).Should().BeFalse("the card is headed by the post's title");
        }
    }
}
