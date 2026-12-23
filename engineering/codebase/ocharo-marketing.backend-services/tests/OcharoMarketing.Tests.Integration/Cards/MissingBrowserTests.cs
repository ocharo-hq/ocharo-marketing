using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Application.Cards.Queries;
using OcharoMarketing.Infrastructure.Cards.Brokers;
using OcharoMarketing.Infrastructure.Cards.QueryHandlers;
using OcharoMarketing.Infrastructure.Cards.Settings;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Cards;

/// <summary>A host without a browser says so, in the status read and in every render.</summary>
public sealed class MissingBrowserTests : IAsyncLifetime
{
    private readonly PlaywrightDocumentRenderingBroker broker = new(
        new CardRendererSettings(Path.Combine(Path.GetTempPath(), "ocharo-no-browser", Guid.NewGuid().ToString("N"))),
        new FakeTimeProvider(),
        NullLogger<PlaywrightDocumentRenderingBroker>.Instance);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await broker.DisposeAsync();

    [Fact]
    public async Task Status_ShouldReportTheMissingCapability()
    {
        var result = await new CardRendererStatusGetQueryHandler(broker)
            .HandleAsync(new CardRendererStatusGetQuery(), CancellationToken.None);

        var status = result.Match(ok => ok.Data, fail => throw new InvalidOperationException(fail.Error.Message));
        status.IsAvailable.Should().BeFalse();
        status.Message.Should().Be(PlaywrightDocumentRenderingBroker.UnavailableMessage);
    }

    [Fact]
    public async Task Render_ShouldAnswer503WithTheReason()
    {
        var refused = await FluentActions
            .Awaiting(() => broker.RenderPdfAsync("<html></html>", CancellationToken.None))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(503);
        refused.Which.Error.Message.Should().Contain("no working browser");
    }
}
