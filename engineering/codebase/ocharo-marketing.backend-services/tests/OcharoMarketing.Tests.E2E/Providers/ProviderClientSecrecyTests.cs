using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OcharoMarketing.Infrastructure;
using Xunit;

namespace OcharoMarketing.Tests.E2E.Providers;

/// <summary>Proves that no provider client leaves an address, which may carry a token, in a span or a log.</summary>
[Collection(CapturedLogsCollection.Name)]
public sealed class ProviderClientSecrecyTests : IAsyncLifetime
{
    /// <summary>Names a plain client of the same host: its address must show, or the capture proves nothing.</summary>
    private const string Control = "control";

    private readonly WebApplication provider = CreateProvider();

    public async Task InitializeAsync()
    {
        provider.Map("/{**path}", () => Results.Json(new { ok = true }));
        await provider.StartAsync();
    }

    public async Task DisposeAsync() => await provider.DisposeAsync();

    [Fact]
    public async Task ProviderClients_ShouldLeaveNoAddressInSpansOrLogs()
    {
        var clients = typeof(InfrastructureAssembly).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false }
                && type.Namespace == "OcharoMarketing.Infrastructure.Providers.Brokers"
                && type.GetConstructors().Any(constructor =>
                    constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(HttpClient))))
            .Select(type => type.Name)
            .ToArray();
        clients.Should().Contain(["TelegramSocialPublishingBroker", "TelegramAccountVerificationBroker"])
            .And.HaveCountGreaterThan(8);
        using var telemetry = new CapturedTelemetry();
        await using var host = await MarketingHost.CreateAsync(
            new Dictionary<string, string?>(), configure: telemetry.Attach);
        var factory = host.Factory.Services.GetRequiredService<IHttpClientFactory>();

        foreach (var name in clients.Append(Control))
        {
            using var client = factory.CreateClient(name);
            using var answer = await client.GetAsync($"{provider.Urls.Single()}/bot{Token(name)}/getMe");
            answer.IsSuccessStatusCode.Should().BeTrue(name);
        }

        // The stand-in provider's own server spans name every address it was asked for; only the caller's count.
        var spans = telemetry.Spans.Where(span => span.Contains("http://127.0.0.1")).ToArray();
        string.Join('\n', spans).Should().Contain(Token(Control), "a plain client's span names the address");
        string.Join('\n', telemetry.Lines).Should().Contain(Token(Control), "a plain client's log names the address");
        foreach (var name in clients)
        {
            spans.Should().NotContain(span => span.Contains(Token(name)), $"{name} writes no span");
            telemetry.Lines.Should().NotContain(line => line.Contains(Token(name)), $"{name} logs no address");
        }
    }

    [Fact]
    public async Task ProviderClients_ShouldFollowNoRedirect()
    {
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>());
        await using var elsewhere = CreateProvider();
        elsewhere.Map("/{**path}", () => Results.Redirect(provider.Urls.Single() + "/taken"));
        await elsewhere.StartAsync();
        using var client = host.Factory.Services.GetRequiredService<IHttpClientFactory>()
            .CreateClient("TelegramSocialPublishingBroker");

        using var answer = await client.GetAsync(elsewhere.Urls.Single() + "/bot");

        ((int)answer.StatusCode).Should().Be(StatusCodes.Status302Found);
    }

    /// <summary>The made-up token one client sends, so a leak names its client.</summary>
    private static string Token(string client) => $"1234:made-up-{client}-token";

    private static WebApplication CreateProvider()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }
}
