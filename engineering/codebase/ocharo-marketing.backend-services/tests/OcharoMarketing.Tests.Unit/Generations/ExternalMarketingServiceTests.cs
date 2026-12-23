using AwesomeAssertions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Generations.Services;
using OcharoMarketing.Infrastructure.Providers;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Generations;

/// <summary>Each connection's hint follows its configuration and the live publishing switch.</summary>
public sealed class ExternalMarketingServiceTests
{
    [Fact]
    public void GetConnections_ShouldAskForSetup_WhenNothingIsConfigured()
    {
        var connections = Service(isConfigured: false, isLive: true).GetConnections();

        connections.Should().OnlyContain(x => x.Status == "not-configured");
        connections.Should().NotContain(x => x.SetupHint.Contains("Live publishing"));
        connections.Single(x => x.Id == "openai").SetupHint.Should().Contain("Configure Providers:OpenAi");
    }

    [Theory]
    [InlineData(true, "on")]
    [InlineData(false, "off")]
    public void GetConnections_ShouldSayWhetherPostsGoOut_WhenTheChannelIsConfigured(bool isLive, string state)
    {
        var connections = Service(isConfigured: true, isLive).GetConnections();

        connections.Should().OnlyContain(x => x.Status == "configured");
        connections.Should().NotContain(x => x.SetupHint.Contains("Configure") || x.SetupHint.Contains("pilot"));
        foreach (var id in new[] { "telegram", "x" })
            connections.Single(x => x.Id == id).SetupHint.Should().Contain($"Live publishing is {state}");
        foreach (var id in new[] { "instagram", "whatsapp" })
            connections.Single(x => x.Id == id).SetupHint.Should().Contain("no delivery yet");
    }

    [Theory]
    [InlineData("openai", true)]
    [InlineData("gemini", true)]
    [InlineData("telegram", false)]
    public void CanGenerate_ShouldNameOnlyConfiguredGenerators(string provider, bool expected)
    {
        Service(isConfigured: true, isLive: false).CanGenerate(provider).Should().Be(expected);
        Service(isConfigured: false, isLive: false).CanGenerate(provider).Should().BeFalse();
    }

    private static ExternalMarketingService Service(bool isConfigured, bool isLive) => new(
        new OpenAiProviderOptions { Enabled = isConfigured, ApiKey = "test" },
        new GeminiProviderOptions { Enabled = isConfigured, ApiKey = "test" },
        new TelegramProviderOptions { Enabled = isConfigured, BotToken = "test" },
        new XProviderOptions { Enabled = isConfigured, AccessToken = "test", UserId = "1" },
        new InstagramProviderOptions { Enabled = isConfigured, AccessToken = "test", GraphVersion = "v1.0" },
        new WhatsAppProviderOptions
        {
            Enabled = isConfigured,
            AccessToken = "test",
            PhoneNumberId = "1",
            GraphVersion = "v1.0",
        },
        new Fixed(new MarketingOptions { EnableLivePublishing = isLive }));

    private sealed class Fixed(MarketingOptions options) : IOptionsMonitor<MarketingOptions>
    {
        public MarketingOptions CurrentValue => options;

        public MarketingOptions Get(string? name) => options;

        public IDisposable? OnChange(Action<MarketingOptions, string?> listener) => null;
    }
}
