using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using OcharoMarketing.Infrastructure.Deliveries.Settings;
using OcharoMarketing.Tests.E2E.Posts;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Core;

/// <summary>Covers what the host refuses at its start, what it trusts, and the delivery limit it tells.</summary>
public sealed class HostSettingsTests
{
    [Theory]
    [InlineData("Marketing:Publication:MaximumLateness", "00:00:00", "must be above zero")]
    [InlineData("Marketing:Publication:MaximumAttempts", "0", "must be at least 1")]
    [InlineData("Marketing:Publication:RetryDelay", "-00:01:00", "must be above zero")]
    [InlineData("Marketing:Publication:ClaimLease", "00:05:00", "must be above a provider call's 5 minutes")]
    [InlineData("Marketing:CatalogueBaseUrl", "catalogue.test", "must be an absolute http(s) address")]
    [InlineData("Identity:Resource:Uri", "http://marketing.test/", "must be an absolute HTTPS address")]
    [InlineData("Providers:Telegram:BotId", "ocharo_bot", "must be the bot's numeric id")]
    [InlineData("Providers:Telegram:DestinationChatId", "@ocharo", "must be the chat's numeric id")]
    [InlineData("Providers:X:UserId", "ocharo", "must be the account's numeric id")]
    [InlineData("Providers:Instagram:GraphVersion", "25", "must be a Graph API version, such as v25.0")]
    [InlineData("Providers:WhatsApp:PhoneNumberId", "+998", "must be the phone number's numeric id")]
    [InlineData("Providers:OpenAi:TextModel", "a model", "must name a model by")]
    [InlineData("Providers:Gemini:ImageModel", "../models", "must name a model by")]
    public async Task Host_ShouldRefuseToStartAndNameTheKey_WhenASettingIsWrong(string key, string value, string rule)
    {
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?> { [key] = value });

        var refused = FluentActions.Invoking(() => host.Client()).Should().Throw<Exception>().Which.ToString();

        refused.Should().Contain(key.Split(':')[^1]).And.Contain(rule);
    }

    [Fact]
    public async Task Host_ShouldStart_WhenNoProviderIsConfigured()
    {
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>
        {
            ["Providers:Telegram:BotId"] = "",
            ["Providers:X:UserId"] = "",
            ["Providers:Instagram:GraphVersion"] = "",
            ["Identity:Resource:Uri"] = "",
        });
        using var client = host.Client();

        using var health = await client.GetAsync("/health");

        health.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("Development", "http://catalogue.test", true)]
    [InlineData("Production", "https://catalogue.test", true)]
    [InlineData("Production", "http://catalogue.test", false)]
    public async Task CatalogueAddress_ShouldNeedHttps_OutsideDevelopment(string environment, string address, bool runs)
    {
        await using var host = await MarketingHost.CreateAsync(
            new Dictionary<string, string?> { ["Marketing:CatalogueBaseUrl"] = address },
            configure: builder => builder.UseEnvironment(environment));

        var start = FluentActions.Invoking(() => host.Client().Dispose());

        if (runs) start.Should().NotThrow();
        else start.Should().Throw<Exception>().Which.ToString().Should().Contain("must be an absolute HTTPS address");
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.Unauthorized)]
    [InlineData("Production", HttpStatusCode.Forbidden)]
    public async Task LocalViteOrigin_ShouldBeTrusted_OnlyInDevelopment(string environment, HttpStatusCode expected)
    {
        await using var host = await MarketingHost.CreateAsync(
            new Dictionary<string, string?>(), configure: builder => builder.UseEnvironment(environment));
        using var client = host.Client();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/marketing/drafts");
        request.Headers.Add("Origin", "https://localhost:8358");

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task DeliverySettings_ShouldSayHowLateAPostMayStillGoOut()
    {
        await using var host = await PostHost.CreateAsync(("Marketing:Publication:MaximumLateness", "02:30:00"));
        using var client = await host.SignedInAsync(Viewer);
        host.Host.Factory.Services.GetRequiredService<PublicationSettings>().MaximumLateness
            .Should().Be(TimeSpan.FromMinutes(150));

        var workspace = JsonDocument.Parse(await client.GetStringAsync("/api/marketing/workspace")).RootElement;
        var operations = JsonDocument.Parse(await client.GetStringAsync("/api/marketing/operations")).RootElement;

        workspace.GetProperty("deliverySettings").GetProperty("maximumLatenessMinutes").GetInt32().Should().Be(150);
        operations.GetProperty("delivery").GetProperty("maximumLatenessMinutes").GetInt32().Should().Be(150);
    }
}
