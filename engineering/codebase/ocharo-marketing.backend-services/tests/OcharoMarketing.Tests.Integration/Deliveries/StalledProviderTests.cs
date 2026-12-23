using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Infrastructure.Deliveries.BackgroundServices;
using OcharoMarketing.Infrastructure.Deliveries.Services;
using OcharoMarketing.Infrastructure.Operations.Services;
using OcharoMarketing.Infrastructure.Providers.Brokers;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Providers;
using WoD.Sdk.Beta.Be.Testing;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A provider that stops mid-answer holds neither the next post nor a shutdown.</summary>
public sealed class StalledProviderTests : IAsyncLifetime
{
    private const string TelegramAccepted = """{"ok":true,"result":{"message_id":9001,"chat":{"id":-1001}}}""";
    private const string XAccepted = """{"data":{"id":"9001"}}""";
    private const string XUploaded = """{"data":{"id":"555","expires_after_secs":86400}}""";
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Worker_ShouldPublishTheNextPost_WhenAnAnswerStalls()
    {
        await using var db = harness.Database.NewContext();
        var first = await harness.DueAsync(db);
        var second = await harness.DueAsync(db);
        var calls = 0;
        var handler = new ScriptedProviderHandler(_ => Interlocked.Increment(ref calls) == 1
            ? ScriptedProviderHandler.Stalled(HttpStatusCode.OK)
            : ScriptedProviderHandler.Json(HttpStatusCode.OK, TelegramAccepted));
        await using var services = Services(handler, TimeSpan.FromMilliseconds(500));
        using var worker = Worker(services);

        await worker.StartAsync(default);

        await UntilAsync(second.Id, PublicationStatus.Published);
        (await harness.OperationAsync(first.Id)).Status.Should().Be(PublicationStatus.Unknown);
        handler.Paths.Should().HaveCount(2);
        await worker.StopAsync(default);
    }

    [Fact]
    public async Task Worker_ShouldStopWithinItsGrace_AndLeaveTheCallUnknown()
    {
        harness.Publication.CurrentValue = new() { ShutdownGrace = TimeSpan.FromMilliseconds(300) };
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        var handler = new ScriptedProviderHandler(_ => ScriptedProviderHandler.Stalled(HttpStatusCode.OK));
        await using var services = Services(handler, TimeSpan.FromMinutes(5));
        using var worker = Worker(services);
        await worker.StartAsync(default);
        await PollingExtensions.UntilAsync(
            () => Task.FromResult(handler.Paths.Count),
            count => count == 1,
            TimeSpan.FromSeconds(15),
            TimeSpan.FromMilliseconds(25));

        await worker.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(8));

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Unknown);
    }

    [Fact]
    public async Task Process_ShouldKeepThePostQueued_WhenTheServiceStopsBetweenTheUploadAndThePost()
    {
        harness.Publication.CurrentValue = new() { ShutdownGrace = TimeSpan.Zero };
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db, ChannelType.X);
        using var stopping = new CancellationTokenSource();
        var handler = new ScriptedProviderHandler(request => ScriptedProviderHandler.Json(
            HttpStatusCode.OK,
            request.RequestUri!.AbsolutePath.EndsWith("/media/upload") ? XUploaded : XAccepted));
        using var client = new HttpClient(handler);
        var broker = new StoppingBroker(new(client, harness.XOptions, harness.Clock), stopping);
        await using var stopped = harness.Database.NewContext();

        await harness.Service(stopped, broker).ProcessNextAsync(stopping.Token);

        var waiting = await harness.OperationAsync(plan.Id);
        waiting.Status.Should().Be(PublicationStatus.Queued);
        waiting.Receipt!.Stage.Should().Be("media_uploaded");
        handler.Paths.Should().ContainSingle().Which.Should().EndWith("/media/upload");

        await using var restarted = harness.Database.NewContext();
        await harness.Service(restarted, new XSocialPublishingBroker(client, harness.XOptions, harness.Clock))
            .ProcessNextAsync(default);

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
        handler.Paths.Should().HaveCount(2);
    }

    private ServiceProvider Services(ScriptedProviderHandler handler, TimeSpan timeout)
    {
        var client = new HttpClient(handler) { Timeout = timeout };
        return new ServiceCollection()
            .AddScoped(_ => harness.Database.NewContext())
            .AddScoped<PublicationService>(provider => harness.Service(
                provider.GetRequiredService<Persistence.OcharoMarketingDbContext>(),
                new TelegramSocialPublishingBroker(client, harness.TelegramOptions)))
            .AddSingleton(client)
            .BuildServiceProvider();
    }

    private PublicationBackgroundService Worker(ServiceProvider services) => new(
        services.GetRequiredService<IServiceScopeFactory>(),
        NullLogger<PublicationBackgroundService>.Instance,
        new WorkerHealthService(harness.Clock),
        MarketingPostgres.NoStore());

    private Task UntilAsync(string scheduleId, PublicationStatus status) => PollingExtensions.UntilAsync(
        () => harness.OperationAsync(scheduleId),
        operation => operation.Status == status,
        TimeSpan.FromSeconds(20),
        TimeSpan.FromMilliseconds(50));

    /// <summary>Stops the service once the upload's receipt is saved, right before the post.</summary>
    private sealed class StoppingBroker(XSocialPublishingBroker broker, CancellationTokenSource stopping)
        : ISocialPublishingBroker
    {
        public string Provider => broker.Provider;
        public IReadOnlySet<string> Capabilities => broker.Capabilities;

        public Task<SocialPublishResult> PublishAsync(SocialPublishRequest request, CancellationToken ct) =>
            broker.PublishAsync(
                request with
                {
                    SaveCheckpointAsync = async (receipt, token) =>
                    {
                        if (receipt.Stage == "media_uploaded")
                        {
                            await stopping.CancelAsync();
                            // The grace is zero, so the call's own token ends right after the stop.
                            await Task.WhenAny(
                                Task.Delay(Timeout.Infinite, token),
                                Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None));
                        }
                        await request.SaveCheckpointAsync!(receipt, token);
                    },
                },
                ct);
    }
}
