using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Deliveries.BackgroundServices;
using OcharoMarketing.Infrastructure.Operations.Services;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Providers;
using WoD.Sdk.Beta.Be.Files.Client;
using WoD.Sdk.Beta.Be.Files.Store;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using WoD.Sdk.Beta.Be.Testing;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A photo WoD Files stops sending holds back only its own post, and that one is tried again.</summary>
public sealed class StalledFilesTests : IAsyncLifetime
{
    private static readonly byte[] Photo = [137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4];

    private readonly DeliveryHarness harness = new();
    private readonly FilesHandler files = new();
    private ServiceProvider client = null!;

    public async Task InitializeAsync()
    {
        await harness.InitializeAsync();
        var services = new ServiceCollection().AddSingleton<TimeProvider>(harness.Clock);
        services.AddFilesClient(options => options.BaseAddress = new Uri("https://files.test/"))
            .ConfigurePrimaryHttpMessageHandler(() => files);
        client = services.BuildServiceProvider();
        await using var db = harness.Database.NewContext();
        await new AssetRepository(db).SaveAssetAsync(
            new AssetModel(
                "front",
                "front.png",
                "image/png",
                Photo.Length,
                AssetRules.Hash(Photo),
                "Test source",
                "/api/marketing/assets/front",
                "front"),
            "",
            default,
            FileId.New().ToString());
        harness.RealAssets = Assets;
    }

    public async Task DisposeAsync()
    {
        await client.DisposeAsync();
        await harness.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Worker_ShouldPublishTheNextPost_WhenAPhotoStalls(bool isHalfSent)
    {
        await using var db = harness.Database.NewContext();
        var first = await harness.DueAsync(db);
        var second = await harness.DueAsync(db);
        files.StallNext(isHalfSent ? Photo[..6] : null);
        await using var services = new ServiceCollection()
            .AddScoped(_ => harness.Database.NewContext())
            .AddScoped(provider => harness.Service(provider.GetRequiredService<OcharoMarketingDbContext>()))
            .BuildServiceProvider();
        using var worker = new PublicationBackgroundService(
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PublicationBackgroundService>.Instance,
            new WorkerHealthService(harness.Clock),
            MarketingPostgres.NoStore());

        await worker.StartAsync(default);
        await files.Stalled.WaitAsync(TimeSpan.FromSeconds(20));
        harness.Clock.Advance(TimeSpan.FromMinutes(1));

        await PollingExtensions.UntilAsync(
            () => harness.OperationAsync(second.Id),
            operation => operation.Status == PublicationStatus.Published,
            TimeSpan.FromSeconds(20),
            TimeSpan.FromMilliseconds(50));
        await worker.StopAsync(default);
        var waiting = await harness.OperationAsync(first.Id);
        waiting.Status.Should().Be(PublicationStatus.Queued);
        waiting.Phase.Should().Be("retry_scheduled");
        waiting.Message.Should().StartWith("WoD Files is unavailable");
        harness.Telegram.Requests.Should().ContainSingle().Which.Media!.Single().Data.Should().Equal(Photo);
    }

    private IAssetService Assets(OcharoMarketingDbContext db)
    {
        var assets = new AssetRepository(db);
        var posts = new PostRepository(db);
        var options = Options.Create(new MarketingOptions());
        return ActivatorUtilities.CreateInstance<FilesAssetService>(
            client,
            assets,
            posts,
            new LocalAssetService(assets, posts, new LocalFileBlobRepository(Path.GetTempPath()), options),
            options);
    }

    /// <summary>Answers every file with the photo; a stalled answer stops before its headers or halfway.</summary>
    private sealed class FilesHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private byte[]? half;
        private int stalls;

        /// <summary>Gets a task that ends once an answer stalled.</summary>
        public Task Stalled => stalled.Task;

        public void StallNext(byte[]? sent)
        {
            half = sent;
            Volatile.Write(ref stalls, 1);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Interlocked.Exchange(ref stalls, 0) == 0) return Answer(new ByteArrayContent(Photo));
            stalled.SetResult();
            if (half is null) await Task.Delay(Timeout.Infinite, ct);
            return Answer(new StreamContent(new StalledStream(half)));
        }

        private static HttpResponseMessage Answer(HttpContent content)
        {
            content.Headers.ContentType = new("image/png");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }
    }
}
