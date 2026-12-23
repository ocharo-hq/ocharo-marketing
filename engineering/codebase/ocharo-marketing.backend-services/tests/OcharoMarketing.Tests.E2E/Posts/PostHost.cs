using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Tests.Support;

namespace OcharoMarketing.Tests.E2E.Posts;

/// <summary>Runs a host with one product (<c>nimcha</c>) and its <c>front</c> image, and a post's calls.</summary>
internal sealed class PostHost : IAsyncDisposable
{
    private readonly MarketingHost host;

    private PostHost(MarketingHost host) => this.host = host;

    /// <summary>Gets the host.</summary>
    public MarketingHost Host => host;

    public static Task<PostHost> CreateAsync(params (string Key, string Value)[] settings) =>
        CreateAsync(null, settings);

    /// <summary>Creates a host with some of its services replaced.</summary>
    public static async Task<PostHost> CreateAsync(
        Action<IWebHostBuilder>? configure,
        params (string Key, string Value)[] settings)
    {
        var host = await MarketingHost.CreateAsync(
            settings.ToDictionary(x => x.Key, x => (string?)x.Value), configure: configure);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAssetService>().SaveAsync(
            CardFixtures.Image(true).Bytes, "front.png", "Test front", "front", default, "front");
        await scope.ServiceProvider.GetRequiredService<IMarketingRepository>().SeedAsync(
            new BrandModel("Ocharo", "Asia/Tashkent", null),
            [new ProductModel("nimcha", "Nimcha vest", "Vest", "", "", "front", ["front"], [], null, "UZS", "review",
                "test", [])],
            default);
        return new PostHost(host);
    }

    /// <summary>A client signed in as a person.</summary>
    public Task<HttpClient> SignedInAsync(MarketingTestIdentity.Person person) =>
        MarketingTestIdentity.SignedIn(host.Factory, person);

    /// <summary>Saves a post of the seeded product and returns the answer.</summary>
    public static async Task<JsonElement> SaveAsync(HttpClient client, string caption, params string[] channels)
    {
        var input = new
        {
            operationId = Guid.NewGuid(),
            title = "Nimcha",
            productId = "nimcha",
            presetId = "t02-bone",
            locale = "en",
            caption,
            channels = channels.Length == 0 ? ["telegram"] : channels,
        };
        return await ReadAsync(await client.PostAsJsonAsync("/api/marketing/drafts", input));
    }

    /// <summary>Approves a post and plans it on Telegram in the given number of days.</summary>
    public static async Task<JsonElement> PlanAsync(HttpClient client, JsonElement draft, int days = 1)
    {
        var id = draft.GetProperty("id").GetString();
        var route = "/api/marketing/drafts/" + id;
        await ReadAsync(await client.PostAsJsonAsync(route + "/approve", new { expectedRevision = 1 }));
        var at = DateTimeOffset.UtcNow.AddDays(days);
        var input = new { expectedRevision = 1, channel = "telegram", scheduledAt = at };
        return await ReadAsync(await client.PostAsJsonAsync(route + "/schedule", input));
    }

    /// <summary>Reads an answer's document after checking its status.</summary>
    public static async Task<JsonElement> ReadAsync(
        HttpResponseMessage response,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(status, body);
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    public ValueTask DisposeAsync() => host.DisposeAsync();
}
