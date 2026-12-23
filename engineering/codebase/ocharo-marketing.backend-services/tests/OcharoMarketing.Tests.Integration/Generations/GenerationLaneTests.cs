using System.Collections.Concurrent;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Infrastructure.Cards.Services;
using OcharoMarketing.Infrastructure.Generations.BackgroundServices;
using OcharoMarketing.Infrastructure.Generations.Services;
using OcharoMarketing.Infrastructure.Operations.Services;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence.Generations.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Jobs.Core;
using WoD.Sdk.Beta.Be.Jobs.Core.PersonOperations;
using WoD.Sdk.Beta.Be.Storage.Core;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using WoD.Sdk.Beta.Be.Testing;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Generations;

/// <summary>Covers the generation worker: what each failure becomes, and that a paid call is made once.</summary>
public sealed class GenerationLaneTests : IAsyncLifetime
{
    private static readonly byte[] Png = [137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3];
    private readonly MarketingDatabase database = new();
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));
    private readonly StubBroker broker = new();
    private readonly StubAssets assets = new();
    private readonly StubCards cards = new();
    private readonly string blobRoot = Path.Combine(
        Path.GetTempPath(),
        "ocharo-marketing-tests",
        Guid.NewGuid().ToString("N"));

    public Task InitializeAsync() => database.InitializeAsync();

    public async Task DisposeAsync()
    {
        await database.DisposeAsync();
        if (Directory.Exists(blobRoot)) Directory.Delete(blobRoot, true);
    }

    [Fact]
    public async Task Image_ShouldStoreItsOutput_WhenTheProviderAnswers()
    {
        await QueueImageAsync();

        var job = await RunAsync("image");

        job.OutputAssetIds.Should().Equal("image-image-1");
        assets.Saved["image-image-1"].Should().Equal(Png);
        Kept().Should().BeEmpty();
    }

    [Fact]
    public async Task Image_ShouldFail_WhenAReferenceCannotBeReadBeforeTheCall()
    {
        assets.OnRead = () => throw new AppException(MarketingErrors.NotFound("Asset not found."));
        await QueueImageAsync("reference");
        await using var host = Start();

        var job = await UntilAsync("image", GenerationJobStatus.Failed);

        job.Message.Should().Be("Nothing was sent to the provider. Asset not found.");
        broker.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(BrokerOutcome.Rejected)]
    [InlineData(BrokerOutcome.Unsupported)]
    public async Task Image_ShouldFailWithTheProvidersReason_WhenItRefuses(BrokerOutcome outcome)
    {
        broker.OnCall = _ => Task.FromResult(new ImageGenerationResult(outcome, "openai", [], "code", "Why."));
        await QueueImageAsync();
        await using var host = Start();

        (await UntilAsync("image", GenerationJobStatus.Failed)).Message.Should().Be("Why.");
    }

    [Theory]
    [InlineData(BrokerOutcome.Ambiguous)]
    [InlineData(BrokerOutcome.Pending)]
    [InlineData(BrokerOutcome.Succeeded)]
    public async Task Image_ShouldSayThatANewRequestPaysAgain_WhenTheOutcomeIsUnknown(BrokerOutcome outcome)
    {
        broker.OnCall = _ => Task.FromResult(new ImageGenerationResult(
            outcome, "openai", [], "outcome_unknown", "Provider outcome is unknown; reconcile before retrying."));
        await QueueImageAsync();
        await using var host = Start();

        (await UntilAsync("image", GenerationJobStatus.Unknown)).Message.Should().Be(
            "The image may be paid for, but none came back. "
                + "Check the provider's history; a new request pays again.");
    }

    [Fact]
    public async Task Image_ShouldBeUnknown_WhenTheCallBreaksUnexpectedly()
    {
        broker.OnCall = _ => throw new InvalidOperationException("private detail");
        await QueueImageAsync();
        await using var host = Start();

        var job = await UntilAsync("image", GenerationJobStatus.Unknown);

        job.Message.Should().Contain("Inspect provider history").And.NotContain("private detail");
    }

    [Fact]
    public async Task Image_ShouldBeStoredLaterWithoutAnotherCall_WhenTheStoreIsDown()
    {
        assets.OnSave = () => throw new AppException(MarketingErrors.Unavailable("WoD Files is unavailable."));
        await QueueImageAsync();
        await using (Start())
        {
            var waiting = await UntilAsync(
                "image",
                job => job is { Status: GenerationJobStatus.Queued, Message: not null });
            waiting.Message.Should().Contain("saving it is tried again");
            Kept().Should().ContainSingle();
        }
        assets.OnSave = null;
        clock.Advance(TimeSpan.FromMinutes(1));

        // Another host picks the job up, as after a restart.
        var done = await RunAsync("image");

        broker.Calls.Should().Be(1);
        assets.Saved[done.OutputAssetIds.Single()].Should().Equal(Png);
        Kept().Should().BeEmpty();
    }

    [Fact]
    public async Task Image_ShouldBeUnknownAndKept_WhenTheStoreRefusesIt()
    {
        assets.OnSave = () => throw new AppException(MarketingErrors.TooLarge("Choose a smaller image."));
        await QueueImageAsync();
        await using var host = Start();

        var job = await UntilAsync("image", GenerationJobStatus.Unknown);

        job.Message.Should().Contain("kept on the server").And.EndWith("Choose a smaller image.");
        broker.Calls.Should().Be(1);
        Kept().Should().ContainSingle();
    }

    [Fact]
    public async Task Card_ShouldRender_WhileAPaidCallIsRunning()
    {
        var answer = new TaskCompletionSource<ImageGenerationResult>();
        broker.OnCall = ct => answer.Task.WaitAsync(ct);
        await QueueImageAsync();
        await using var host = Start();
        await broker.Called.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await QueueCardAsync();

        (await UntilAsync("card", GenerationJobStatus.Completed)).OutputAssetIds.Should().Equal("card-card");
        (await JobAsync("image")).Status.Should().Be(GenerationJobStatus.Running);
        answer.SetResult(Images());
        await UntilAsync("image", GenerationJobStatus.Completed);
    }

    [Fact]
    public async Task Stop_ShouldQueueAnUnsentPaidJobAndACardAtOnce()
    {
        var reading = new TaskCompletionSource();
        assets.OnReadAsync = async ct =>
        {
            reading.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        };
        cards.OnRenderAsync = ct => Task.Delay(Timeout.Infinite, ct);
        await QueueImageAsync("reference");
        await QueueCardAsync();
        await using (Start())
        {
            await reading.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await UntilAsync("card", GenerationJobStatus.Running);
        }

        (await JobAsync("image")).Status.Should().Be(GenerationJobStatus.Queued);
        (await JobAsync("card")).Status.Should().Be(GenerationJobStatus.Queued);
        broker.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Stop_ShouldRecordASentPaidJobUnknownAtOnce()
    {
        // The transport turns a cancelled call into an ambiguous answer.
        broker.OnCall = async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            return new ImageGenerationResult(BrokerOutcome.Ambiguous, "openai", [], "outcome_unknown", "Unknown.");
        };
        await QueueImageAsync();
        await using (Start())
            await broker.Called.Task.WaitAsync(TimeSpan.FromSeconds(10));

        (await JobAsync("image")).Status.Should().Be(GenerationJobStatus.Unknown);
    }

    [Fact]
    public async Task Stop_ShouldQueueAPaidJob_WhenTheCallWasStoppedBeforeItLeft()
    {
        broker.OnCall = async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            return new ImageGenerationResult(BrokerOutcome.Rejected, "openai", [], "cancelled_before_send", "Stopped.");
        };
        await QueueImageAsync();
        await using (Start())
            await broker.Called.Task.WaitAsync(TimeSpan.FromSeconds(10));

        (await JobAsync("image")).Status.Should().Be(GenerationJobStatus.Queued);
    }

    [Fact]
    public async Task Stop_ShouldKeepAnAnsweredCallsImages()
    {
        var saving = new TaskCompletionSource();
        assets.OnSaveAsync = async ct =>
        {
            saving.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        };
        await QueueImageAsync();
        await using (Start())
            await saving.Task.WaitAsync(TimeSpan.FromSeconds(10));
        (await JobAsync("image")).Status.Should().Be(GenerationJobStatus.Queued);
        assets.OnSaveAsync = null;

        await using var next = Start();

        await UntilAsync("image", GenerationJobStatus.Completed);
        broker.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Image_ShouldBeUnknown_WhenThePersonLosesAccessDuringTheCall()
    {
        broker.OnCall = async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            return new ImageGenerationResult(BrokerOutcome.Ambiguous, "openai", [], "outcome_unknown", "Unknown.");
        };
        var person = new JobRequester(
            MarketingPostgres.Member.ToString(),
            MarketingPostgres.Organizations[0].ToString());
        await QueueImageAsync(requestedBy: person);
        await using var host = Start();
        await broker.Called.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await host.Operations.AccessLostAsync(person.Subject, person.OrganizationId);

        (await UntilAsync("image", GenerationJobStatus.Unknown)).Message.Should().Contain("no longer has access");
    }

    private static ImageGenerationResult Images() => new(
        BrokerOutcome.Succeeded,
        "openai",
        [new GeneratedImage(Png, "image/png")],
        "generated",
        "Review.",
        null,
        "model-1");

    private string[] Kept() => Directory.Exists(blobRoot)
        ? Directory.GetFiles(blobRoot, "*", SearchOption.AllDirectories)
        : [];

    private Task QueueImageAsync(string? reference = null, JobRequester? requestedBy = null) => QueueAsync(
        "image",
        GenerationJobType.Image,
        new ImageGenerationInput("openai", "Prompt", reference is null ? [] : [reference]),
        requestedBy);

    private Task QueueCardAsync() => QueueAsync(
        "card",
        GenerationJobType.Card,
        new CardRenderPayload("<html></html>", "t02-bone"),
        null);

    private async Task QueueAsync<T>(string id, GenerationJobType kind, T payload, JobRequester? requestedBy)
    {
        await using var db = database.NewContext();
        await new GenerationJobRepository(db).EnqueueAsync(
            new(id, kind, "openai", "Prompt", null, GenerationJobStatus.Queued, clock.GetUtcNow(), [], null),
            MarketingJson.Write(payload),
            requestedBy,
            default);
    }

    /// <summary>Runs a job on a host of its own that stops after it: its kept images are deleted last.</summary>
    private async Task<GenerationJobModel> RunAsync(string id)
    {
        await using var host = Start();
        return await UntilAsync(id, GenerationJobStatus.Completed);
    }

    private Task<GenerationJobModel> UntilAsync(string id, GenerationJobStatus status) =>
        UntilAsync(id, job => job.Status == status);

    private Task<GenerationJobModel> UntilAsync(string id, Func<GenerationJobModel, bool> isReached) =>
        PollingExtensions.UntilAsync(
            () => JobAsync(id),
            isReached,
            TimeSpan.FromSeconds(15),
            TimeSpan.FromMilliseconds(25));

    private async Task<GenerationJobModel> JobAsync(string id)
    {
        await using var db = database.NewContext();
        return (await new MarketingRepository(db).GetLatestJobsAsync(100, default)).Single(x => x.Id == id);
    }

    private Host Start()
    {
        var services = new ServiceCollection().AddLogging()
            .AddSingleton<TimeProvider>(clock)
            .AddScoped(_ => database.NewContext())
            .AddScoped<IGenerationJobRepository, GenerationJobRepository>()
            .AddSingleton<IBlobRepository>(new LocalFileBlobRepository(blobRoot))
            .AddSingleton<IAssetService>(assets)
            .AddSingleton<ICardRenderingService>(cards)
            .AddSingleton<IExternalMarketingService>(new Connections())
            .AddSingleton<IImageGenerationBroker>(broker)
            .AddScoped<IImageGenerationService, ImageGenerationService>()
            .AddPersonOperations()
            .BuildServiceProvider();
        return new Host(services, clock);
    }

    /// <summary>One started worker, stopped as a host shutdown stops it.</summary>
    private sealed class Host : IAsyncDisposable
    {
        private readonly ServiceProvider services;
        private readonly GenerationBackgroundService worker;

        public Host(ServiceProvider services, TimeProvider time)
        {
            this.services = services;
            Operations = services.GetRequiredService<IPersonOperationTracker>();
            worker = new GenerationBackgroundService(
                services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<GenerationBackgroundService>.Instance,
                new WorkerHealthService(time),
                Operations,
                time,
                MarketingPostgres.NoStore());
            worker.StartAsync(default).GetAwaiter().GetResult();
        }

        public IPersonOperationTracker Operations { get; }

        public async ValueTask DisposeAsync()
        {
            await worker.StopAsync(default);
            worker.Dispose();
            await services.DisposeAsync();
        }
    }

    private sealed class Connections : IExternalMarketingService
    {
        public IReadOnlyList<ConnectionModel> GetConnections() => [];

        public bool CanGenerate(string provider) => true;
    }

    private sealed class StubBroker : IImageGenerationBroker
    {
        private int calls;

        public string Provider => "openai";

        public int Calls => calls;

        public TaskCompletionSource Called { get; } = new();

        public Func<CancellationToken, Task<ImageGenerationResult>>? OnCall { get; set; }

        public Task<ImageGenerationResult> GenerateAsync(ImageGenerationRequest request, CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            Called.TrySetResult();
            return OnCall is null ? Task.FromResult(Images()) : OnCall(ct);
        }
    }

    private sealed class StubCards : ICardRenderingService
    {
        public Func<CancellationToken, Task>? OnRenderAsync { get; set; }

        public IReadOnlyList<CardPreset> GetPresets() => [];

        public CardPreview Compose(CardCompositionInput input) => throw new NotSupportedException();

        public async Task<byte[]> RenderPngAsync(string html, CancellationToken cancellationToken)
        {
            if (OnRenderAsync is not null) await OnRenderAsync(cancellationToken);
            return Png;
        }

        public Task<byte[]> RenderAtlasPdfAsync(IReadOnlyList<CardAtlasItem> items, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class StubAssets : IAssetService
    {
        public ConcurrentDictionary<string, byte[]> Saved { get; } = new();

        public Action? OnRead { get; set; }

        public Func<CancellationToken, Task>? OnReadAsync { get; set; }

        public Action? OnSave { get; set; }

        public Func<CancellationToken, Task>? OnSaveAsync { get; set; }

        public async Task<PrivateAssetContent> ReadAsync(string id, CancellationToken cancellationToken)
        {
            OnRead?.Invoke();
            if (OnReadAsync is not null) await OnReadAsync(cancellationToken);
            return new PrivateAssetContent(Asset(id, Png), Png);
        }

        public Task<AssetContent> OpenAsync(string id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task<AssetModel> SaveAsync(
            byte[] bytes,
            string fileName,
            string provenance,
            string role,
            CancellationToken cancellationToken,
            string? id = null)
        {
            OnSave?.Invoke();
            if (OnSaveAsync is not null) await OnSaveAsync(cancellationToken);
            Saved[id!] = bytes;
            return Asset(id!, bytes);
        }

        public Task<byte[]> ExportDraftAsync(string id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        private static AssetModel Asset(string id, byte[] bytes) =>
            new(id, "image.png", "image/png", bytes.Length, "sha", "Test", $"/api/marketing/assets/{id}", "front");
    }
}
