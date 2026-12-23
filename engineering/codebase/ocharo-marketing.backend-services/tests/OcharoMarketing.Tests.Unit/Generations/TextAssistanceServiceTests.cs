using AwesomeAssertions;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Generations.Services;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Generations;

/// <summary>A suggestion comes back typed, and a refused call keeps its status.</summary>
public sealed class TextAssistanceServiceTests
{
    [Fact]
    public async Task Assist_ShouldReturnTheSuggestionWithItsProviderAndModel()
    {
        var broker = new StubBroker(new(BrokerOutcome.Succeeded, "openai", "A caption.", "suggested", "", "model-1"));

        var suggestion = await Service(broker, isEnabled: true).AssistAsync("Write", "copy", LocaleType.Ru, default);

        suggestion.Should().Be(new TextAssistanceModel("A caption.", "openai", "model-1"));
        broker.Request!.Locale.Should().Be("ru");
    }

    [Theory]
    [InlineData(BrokerOutcome.Unsupported, 422)]
    [InlineData(BrokerOutcome.Rejected, 502)]
    [InlineData(BrokerOutcome.Ambiguous, 502)]
    public async Task Assist_ShouldAnswerTheProvidersRefusal(BrokerOutcome outcome, int status)
    {
        var service = Service(new StubBroker(new(outcome, "openai", null, "code", "Why.")), isEnabled: true);

        var refused = await FluentActions
            .Awaiting(() => service.AssistAsync("Write", "copy", LocaleType.En, default))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(status);
        refused.Which.Error.Message.Should().Be("Why.");
    }

    [Fact]
    public async Task Assist_ShouldMakeNoCall_WhenTheProviderIsDisabled()
    {
        var broker = new StubBroker(new(BrokerOutcome.Succeeded, "openai", "text", "", ""));

        await FluentActions
            .Awaiting(() => Service(broker, isEnabled: false).AssistAsync("Write", "copy", LocaleType.En, default))
            .Should().ThrowExactlyAsync<AppException>();

        broker.Request.Should().BeNull();
    }

    private static TextAssistanceService Service(StubBroker broker, bool isEnabled) =>
        new([broker], new Connections(isEnabled));

    private sealed class Connections(bool isEnabled) : IExternalMarketingService
    {
        public IReadOnlyList<ConnectionModel> GetConnections() => [];

        public bool CanGenerate(string provider) => isEnabled;
    }

    private sealed class StubBroker(ContentAssistanceResult result) : IContentAssistanceBroker
    {
        public string Provider => "openai";

        public ContentAssistanceRequest? Request { get; private set; }

        public Task<ContentAssistanceResult> AssistAsync(ContentAssistanceRequest request, CancellationToken ct)
        {
            Request = request;
            return Task.FromResult(result);
        }
    }
}
