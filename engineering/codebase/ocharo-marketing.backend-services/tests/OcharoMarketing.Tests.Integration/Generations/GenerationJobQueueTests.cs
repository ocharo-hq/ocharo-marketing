using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Generations.Commands;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Generations.CommandHandlers;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Generations.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Support.Core;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Generations;

/// <summary>A queued image job keeps what it was asked for, so the desk can queue it again.</summary>
public sealed class GenerationJobQueueTests : IAsyncLifetime
{
    private readonly MarketingDatabase database = new();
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

    [Theory]
    [InlineData(true, "model-1")]
    [InlineData(false, null)]
    public async Task Queue_ShouldAnswerAndStoreTheReferencesAndModel(bool hasReference, string? model)
    {
        await using var db = database.NewContext();
        var assets = Assets(db);
        await assets.SaveAsync(CardFixtures.Image(true).Bytes, "front.png", "Test", "front", default, "front");
        string[] references = hasReference ? ["front"] : [];
        var handler = Handler(db);

        var result = await handler.HandleAsync(
            Command(new("openai", "Prompt", references, null, model)),
            default);

        var answered = result.Match(ok => ok.Data, fail => throw new InvalidOperationException(fail.Error.Message));
        var stored = (await new MarketingRepository(db).GetLatestJobsAsync(100, default))
            .Should().ContainSingle().Which;
        foreach (var job in new[] { answered, stored })
        {
            job.ReferenceAssetIds.Should().Equal(references);
            job.Model.Should().Be(model);
        }
        var wire = JsonSerializer.Deserialize<JsonElement>(MarketingJson.Write(answered));
        wire.GetProperty("referenceAssetIds").GetArrayLength().Should().Be(references.Length);
        wire.GetProperty("model").GetString().Should().Be(model);
    }

    [Fact]
    public async Task Queue_ShouldRefuseAPaidJob_WhenTheCatalogueWithdrewItsProduct()
    {
        await using var db = database.NewContext();
        var products = new ProductRepository(db);
        await products.UpsertProductAsync(
            new("nimcha", "Nimcha vest", "Vest", "", "", "front", ["front"], [], null, "UZS", "review", "test", []),
            ProductSourceType.Catalogue,
            default);
        await products.WithdrawAbsentAsync(ProductSourceType.Catalogue, [], DateTimeOffset.UtcNow, default);

        var refused = await FluentActions
            .Awaiting(() => Handler(db)
                .HandleAsync(
                    Command(new("openai", "Prompt", [], "nimcha", null)),
                    default)
                .AsTask())
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(409);
        refused.Which.Message.Should().StartWith("Nimcha vest was withdrawn from the catalogue on ");
        (await new MarketingRepository(db).GetLatestJobsAsync(100, default)).Should().BeEmpty();
    }

    [Fact]
    public async Task Queue_ShouldAnswerTheFirstJobAsItStands_WhenTheRequestIsSentAgain()
    {
        await using var db = database.NewContext();
        var command = Command(new("openai", "Prompt", [], null, null));
        var first = await Handler(db).HandleAsync(command, default);
        await new GenerationJobRepository(db).ClaimAsync(
            GenerationJobType.Image, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1), default);

        var second = await Handler(db).HandleAsync(command, default);

        var queued = first.Match(ok => ok.Data, fail => throw new InvalidOperationException(fail.Error.Message));
        var running = second.Match(ok => ok.Data, fail => throw new InvalidOperationException(fail.Error.Message));
        (running.Id, running.Status).Should().Be((queued.Id, GenerationJobStatus.Running));
        (await new MarketingRepository(db).GetLatestJobsAsync(100, default)).Should().ContainSingle();
    }

    private LocalAssetService Assets(OcharoMarketingDbContext db) => new(
        new AssetRepository(db),
        new PostRepository(db),
        new LocalFileBlobRepository(blobRoot),
        Options.Create(new MarketingOptions()));

    private GenerationJobQueueCommandHandler Handler(OcharoMarketingDbContext db) => new(
        new GenerationJobRepository(db),
        new ProductRepository(db),
        Assets(db),
        new Connections(),
        new WriteOperationRepository(db, TimeProvider.System),
        TimeProvider.System);

    private static GenerationJobQueueCommand Command(ImageGenerationInput input) =>
        new() { Input = input, WriteOperation = WriteOperations.New() };

    private sealed class Connections : IExternalMarketingService
    {
        public IReadOnlyList<ConnectionModel> GetConnections() => [];

        public bool CanGenerate(string provider) => true;
    }
}
