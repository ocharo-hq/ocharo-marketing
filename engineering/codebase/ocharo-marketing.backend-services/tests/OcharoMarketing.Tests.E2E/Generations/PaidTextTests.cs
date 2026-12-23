using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using OcharoMarketing.Infrastructure.Providers.Brokers;
using OcharoMarketing.Tests.E2E.Posts;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Providers;
using Xunit;

namespace OcharoMarketing.Tests.E2E.Generations;

/// <summary>A paid text with characters that cannot be stored reaches the person cleaned, and is paid once.</summary>
public sealed class PaidTextTests
{
    private const string Answer =
        """
        {"id":"resp_1","output":[{"content":[{"type":"output_text",
         "text":"Ipak\u0000 nimcha\ud83e, \"yangi\" \ud83e\uddf5\n\uddf5tayyor"}]}]}
        """;

    private const string Cleaned = "Ipak nimcha, \"yangi\" \U0001f9f5\ntayyor";

    [Fact]
    public async Task Text_ShouldBeAnsweredCleanedAndStored_WhenItHoldsForbiddenCharacters()
    {
        var provider = new ScriptedProviderHandler(_ => ScriptedProviderHandler.Json(HttpStatusCode.OK, Answer));
        await using var host = await CreateAsync(provider);
        using var client = await host.SignedInAsync(MarketingTestIdentity.Owner);
        var input = new { operationId = Guid.NewGuid(), prompt = "A caption", operation = "caption", locale = "uz" };

        var first = await PostHost.ReadAsync(await client.PostAsJsonAsync("/api/marketing/assist/text", input));
        var repeat = await PostHost.ReadAsync(await client.PostAsJsonAsync("/api/marketing/assist/text", input));

        first.GetProperty("text").GetString().Should().Be(Cleaned);
        repeat.GetRawText().Should().Be(first.GetRawText());
        provider.Paths.Should().ContainSingle();
    }

    [Fact]
    public async Task Analysis_ShouldKeepItsSuggestionCleaned_WhenItHoldsForbiddenCharacters()
    {
        var provider = new ScriptedProviderHandler(_ => ScriptedProviderHandler.Json(HttpStatusCode.OK, Answer));
        await using var host = await CreateAsync(provider);
        using var client = await host.SignedInAsync(MarketingTestIdentity.Owner);
        const string Route = "/api/marketing/source-analysis";

        await PostHost.ReadAsync(await client.PostAsJsonAsync(
            Route, new { operationId = Guid.NewGuid(), assetIds = new[] { "front" }, locale = "uz" }));
        var stored = (await client.GetFromJsonAsync<JsonElement>(Route))[0];

        stored.GetProperty("status").GetString().Should().Be("ready");
        stored.GetProperty("suggestedText").GetString().Should().Be(Cleaned);
    }

    private static Task<PostHost> CreateAsync(HttpMessageHandler provider) => PostHost.CreateAsync(
        builder => builder.ConfigureServices(services =>
            services.AddHttpClient<OpenAiContentAssistanceBroker>().ConfigurePrimaryHttpMessageHandler(() => provider)),
        ("Providers:OpenAi:Enabled", "true"),
        ("Providers:OpenAi:ApiKey", "test-key"));
}
