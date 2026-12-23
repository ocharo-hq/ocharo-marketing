using System.Net;
using AwesomeAssertions;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Infrastructure.Providers;
using OcharoMarketing.Infrastructure.Providers.Brokers;
using OcharoMarketing.Tests.Support.Providers;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Providers;

/// <summary>A provider that sends its headers and then nothing more never holds a call for ever.</summary>
public sealed class StalledAnswerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly TelegramProviderOptions Telegram =
        new() { Enabled = true, BotToken = "fake", BotId = "123", DestinationChatId = "-1001" };
    private static readonly XProviderOptions X = new() { Enabled = true, AccessToken = "fake", UserId = "123" };

    [Theory]
    [InlineData("telegram", HttpStatusCode.OK, BrokerOutcome.Ambiguous)]
    [InlineData("x", HttpStatusCode.OK, BrokerOutcome.Ambiguous)]
    [InlineData("telegram", HttpStatusCode.TooManyRequests, BrokerOutcome.Unavailable)]
    [InlineData("x", HttpStatusCode.TooManyRequests, BrokerOutcome.Unavailable)]
    public async Task Publish_ShouldEndAtTheClientsTimeout(
        string provider, HttpStatusCode status, BrokerOutcome outcome)
    {
        using var client = Stalling(status);

        var result = await PublishAsync(provider, client, default).WaitAsync(Patience);

        result.Outcome.Should().Be(outcome);
        result.RetryAfter.Should().BeNull();
    }

    [Theory]
    [InlineData("openai", HttpStatusCode.OK, BrokerOutcome.Ambiguous)]
    [InlineData("gemini", HttpStatusCode.OK, BrokerOutcome.Ambiguous)]
    [InlineData("openai", HttpStatusCode.TooManyRequests, BrokerOutcome.Unavailable)]
    [InlineData("gemini", HttpStatusCode.TooManyRequests, BrokerOutcome.Unavailable)]
    public async Task Generate_ShouldEndAtTheClientsTimeout(
        string provider, HttpStatusCode status, BrokerOutcome outcome)
    {
        using var client = Stalling(status);
        IImageGenerationBroker broker = provider == "openai"
            ? new OpenAiImageGenerationBroker(client, new() { Enabled = true, ApiKey = "fake" })
            : new GeminiImageGenerationBroker(client, new() { Enabled = true, ApiKey = "fake" });

        var result = await broker.GenerateAsync(new("Prompt", [], null), default).WaitAsync(Patience);

        result.Outcome.Should().Be(outcome);
    }

    [Fact]
    public async Task Reads_ShouldProveNothing_WhenTheAnswerStalls()
    {
        using var client = Stalling(HttpStatusCode.OK);

        var telegram = await new TelegramAccountVerificationBroker(client, Telegram)
            .VerifyAsync(new("-1001", "123"), default).WaitAsync(Patience);
        var x = await new XAccountVerificationBroker(client, X)
            .VerifyAsync(new("123", "123"), default).WaitAsync(Patience);
        var text = await new OpenAiContentAssistanceBroker(client, new() { Enabled = true, ApiKey = "fake" })
            .AssistAsync(new("Prompt", "caption", "en"), default).WaitAsync(Patience);

        telegram.Outcome.Should().Be(BrokerOutcome.Unavailable);
        x.Outcome.Should().Be(BrokerOutcome.Unavailable);
        text.Outcome.Should().NotBe(BrokerOutcome.Succeeded);
    }

    [Theory]
    [InlineData("telegram")]
    [InlineData("x")]
    public async Task Publish_ShouldSayNothingWasSent_WhenItIsStoppedBeforeTheCall(string provider)
    {
        var handler = new ScriptedProviderHandler(_ => ScriptedProviderHandler.Json(HttpStatusCode.OK, "{}"));
        using var client = new HttpClient(handler);

        var result = await PublishAsync(provider, client, new CancellationToken(canceled: true));

        result.Outcome.Should().Be(BrokerOutcome.Unavailable);
        handler.Paths.Should().BeEmpty();
    }

    private static HttpClient Stalling(HttpStatusCode status) =>
        new(new ScriptedProviderHandler(_ => ScriptedProviderHandler.Stalled(status)))
        {
            Timeout = TimeSpan.FromMilliseconds(300),
        };

    private static Task<SocialPublishResult> PublishAsync(string provider, HttpClient client, CancellationToken ct)
    {
        var destination = provider == "x" ? "123" : "-1001";
        ISocialPublishingBroker broker = provider == "x"
            ? new XSocialPublishingBroker(client, X)
            : new TelegramSocialPublishingBroker(client, Telegram);
        return broker.PublishAsync(
            new(destination, "Approved", SaveCheckpointAsync: (_, _) => Task.CompletedTask, AccountId: "123"),
            ct);
    }
}
