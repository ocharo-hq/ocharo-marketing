using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Cards.Brokers;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Cards.Brokers;
using OcharoMarketing.Infrastructure.Cards.Extensions;
using OcharoMarketing.Infrastructure.Cards.Services;
using OcharoMarketing.Infrastructure.Cards.Settings;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Generations.BackgroundServices;
using OcharoMarketing.Infrastructure.Operations.Services;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Generations.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Jobs.Core;
using WoD.Sdk.Beta.Be.Jobs.Core.PersonOperations;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using WoD.Sdk.Beta.Be.Testing;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Cards;

/// <summary>A queued card stores its recipe, never its document, and renders what the preview showed.</summary>
public sealed class CardServiceTests : IAsyncLifetime
{
    private readonly MarketingDatabase database = new();
    private readonly CapturingRenderer renderer = new();
    private readonly string blobRoot = Path.Combine(
        Path.GetTempPath(),
        "ocharo-marketing-tests",
        Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await database.InitializeAsync();
        await using var db = database.NewContext();
        var assets = Assets(db);
        var garment = CardFixtures.Image(true).Bytes;
        await assets.SaveAsync(garment, "front.png", "Test front", "front", default, "front");
        await assets.SaveAsync(garment, "fabric.png", "Test fabric", "fabric", default, "fabric");
        await new ProductRepository(db).UpsertProductAsync(
            new ProductModel(
                "nimcha", "Nimcha", "Vest", "", "", "front", ["front"], [], null, "UZS", "review", "test", []),
            ProductSourceType.Catalogue,
            default);
    }

    public async Task DisposeAsync()
    {
        await database.DisposeAsync();
        if (Directory.Exists(blobRoot)) Directory.Delete(blobRoot, true);
    }

    [Fact]
    public async Task QueueRender_ShouldStoreTheRecipeWithoutTheDocument()
    {
        await using var db = database.NewContext();

        var job = await Service(db).QueueRenderAsync(Input, null, default);

        var stored = await new GenerationJobRepository(db).FindJobPayloadAsync(job.Id, default);
        stored!.Length.Should().BeLessThan(1000);
        var payload = MarketingJson.Read<CardRenderPayload>(stored);
        payload.Html.Should().BeNull();
        payload.PresetId.Should().Be("t01-fabric-right");
        var sha = (await new AssetRepository(db).FindAssetAsync("front", default))!.Json;
        payload.Recipe!.Hero.AssetId.Should().Be("front");
        sha.Should().Contain(payload.Recipe.Hero.Sha256);
        payload.Recipe.Fabric!.AssetId.Should().Be("fabric");
        payload.Recipe.Should().Match<CardRenderRecipeModel>(
            x => x.Title == "Nimcha" && x.Locale == LocaleType.Ru && x.Scale == 0.9 && x.OffsetX == 0.01);
    }

    [Fact]
    public async Task Worker_ShouldRenderTheDocumentThePreviewShowed()
    {
        string expected;
        await using (var db = database.NewContext())
        {
            expected = (await Service(db).PreviewAsync(Input, default)).Html;
            await Service(db).QueueRenderAsync(Input, null, default);
        }

        var job = await RunUntilFinishedAsync(renderer);

        job.Status.Should().Be(GenerationJobStatus.Completed);
        job.OutputAssetIds.Should().Equal($"card-{job.Id}");
        renderer.Html.Should().Be(expected);
    }

    [Fact]
    public async Task Worker_ShouldRenderAnEarlierReleasesDocumentAsStored()
    {
        await using (var db = database.NewContext())
            await new GenerationJobRepository(db).EnqueueAsync(
                new("earlier", GenerationJobType.Card, "local", "Nimcha", "nimcha", GenerationJobStatus.Queued,
                    DateTimeOffset.UtcNow, [], null),
                """{"html":"<html>stored</html>","presetId":"t02-bone"}""",
                null,
                default);

        var job = await RunUntilFinishedAsync(renderer);

        job.Status.Should().Be(GenerationJobStatus.Completed);
        renderer.Html.Should().Be("<html>stored</html>");
    }

    [Fact]
    public async Task Worker_ShouldFailWithTheReason_WhenTheHostHasNoBrowser()
    {
        await using (var db = database.NewContext())
            await Service(db).QueueRenderAsync(Input, null, default);
        await using var missing = new PlaywrightDocumentRenderingBroker(
            new CardRendererSettings(Path.Combine(blobRoot, "no-browser")),
            TimeProvider.System,
            NullLogger<PlaywrightDocumentRenderingBroker>.Instance);

        var job = await RunUntilFinishedAsync(missing);

        job.Status.Should().Be(GenerationJobStatus.Failed);
        job.Message.Should().Be(PlaywrightDocumentRenderingBroker.UnavailableMessage);
    }

    [Fact]
    public async Task ToHtml_ShouldRefuseAnImageThatChangedAfterTheCardWasQueued()
    {
        await using var db = database.NewContext();
        var payload = new CardRenderPayload(null, "t02-bone", new CardRenderRecipeModel(
            "nimcha", "Nimcha", "", LocaleType.Uz, new("front", new string('0', 64)), null, 1, 0, 0));

        await FluentActions
            .Awaiting(() => payload.ToHtmlAsync(new HtmlCardRenderingService(renderer), Assets(db), default))
            .Should().ThrowExactlyAsync<CardCompositionException>().WithMessage("*changed after this card was queued*");
    }

    [Fact]
    public async Task QueueRender_ShouldQueueNothing_WhenTheCardCannotBeDrawn()
    {
        await using var db = database.NewContext();

        await FluentActions
            .Awaiting(() => Service(db).QueueRenderAsync(Input with { FabricAssetId = null }, null, default))
            .Should().ThrowExactlyAsync<CardCompositionException>().WithMessage("*matching fabric*");

        (await db.GenerationJobs.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task QueueRender_ShouldRefuseAWithdrawnProduct()
    {
        await using var db = database.NewContext();
        await new ProductRepository(db).WithdrawAbsentAsync(
            ProductSourceType.Catalogue,
            [],
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            default);

        await FluentActions
            .Awaiting(() => Service(db).QueueRenderAsync(Input, null, default))
            .Should().ThrowExactlyAsync<AppException>().WithMessage("*withdrawn*");

        (await Service(db).PreviewAsync(Input, default)).Html.Should().Contain("Nimcha");
    }

    private static CardInput Input { get; } = new(
        "nimcha", "t01-fabric-right", "Nimcha", "Soft & warm", LocaleType.Ru, "fabric", 0.9, 0.01, 0);

    private LocalAssetService Assets(OcharoMarketingDbContext db) => new(
        new AssetRepository(db),
        new PostRepository(db),
        new LocalFileBlobRepository(blobRoot),
        Options.Create(new MarketingOptions()));

    private CardService Service(OcharoMarketingDbContext db) => new(
        new ProductRepository(db),
        new GenerationJobRepository(db),
        Assets(db),
        new HtmlCardRenderingService(renderer),
        TimeProvider.System);

    private async Task<GenerationJobModel> RunUntilFinishedAsync(IDocumentRenderingBroker browser)
    {
        await using var services = new ServiceCollection().AddLogging()
            .AddScoped(_ => database.NewContext())
            .AddScoped<IGenerationJobRepository, GenerationJobRepository>()
            .AddScoped<IAssetService>(provider => Assets(provider.GetRequiredService<OcharoMarketingDbContext>()))
            .AddSingleton<ICardRenderingService>(new HtmlCardRenderingService(browser))
            .AddPersonOperations()
            .BuildServiceProvider();
        using var worker = new GenerationBackgroundService(
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<GenerationBackgroundService>.Instance,
            new WorkerHealthService(TimeProvider.System),
            services.GetRequiredService<IPersonOperationTracker>(),
            TimeProvider.System,
            MarketingPostgres.NoStore());
        await worker.StartAsync(default);
        try
        {
            return await PollingExtensions.UntilAsync(
                async () =>
                {
                    await using var db = database.NewContext();
                    return (await new MarketingRepository(db).GetLatestJobsAsync(100, default))
                        .Should().ContainSingle().Which;
                },
                job => job.Status is not (GenerationJobStatus.Queued or GenerationJobStatus.Running),
                TimeSpan.FromSeconds(20),
                TimeSpan.FromMilliseconds(25));
        }
        finally { await worker.StopAsync(default); }
    }

    /// <summary>Answers a small PNG and remembers the document it was given.</summary>
    private sealed class CapturingRenderer : IDocumentRenderingBroker
    {
        public string? Html { get; private set; }

        public Task<byte[]> RenderPngAsync(string html, CancellationToken cancellationToken)
        {
            Html = html;
            return Task.FromResult(CardFixtures.Image(true).Bytes);
        }

        public Task<byte[]> RenderPdfAsync(string html, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string?> FindUnavailableReasonAsync(CancellationToken cancellationToken) =>
            Task.FromResult<string?>(null);
    }
}
