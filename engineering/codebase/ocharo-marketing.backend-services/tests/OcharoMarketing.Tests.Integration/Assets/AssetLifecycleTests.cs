using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using OcharoMarketing.Application.Assets.Commands;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Infrastructure.Assets.CommandHandlers;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Generations.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Integration.Posts;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Assets;

/// <summary>Archive, restore and delete of an image, and who holds one back.</summary>
public sealed class AssetLifecycleTests : IAsyncLifetime
{
    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task Delete_ShouldRemoveTheRecordAndItsLocalBytes_WhenNothingUsesTheImage()
    {
        await using var db = rig.NewContext();
        await SaveAsync(db, "spare");
        var folder = Path.Combine(rig.BlobRoot, "originals", "spare");
        Directory.Exists(folder).Should().BeTrue();

        await DeleteAsync(db, "spare");

        Directory.EnumerateFiles(rig.BlobRoot, "*", SearchOption.AllDirectories)
            .Should().NotContain(path => path.StartsWith(folder));
        await RefusedAsync(() => DeleteAsync(db, "spare"), 404);
    }

    [Fact]
    public async Task ArchiveAndDelete_ShouldNameEveryUser_WhenTheImageIsInUse()
    {
        var draft = await rig.ApprovedAsync();
        await rig.PlannedAsync(draft, DateTimeOffset.UtcNow.AddYears(1));
        await using var db = rig.NewContext();

        var archive = await RefusedAsync(
            () => new AssetRepository(db).ArchiveAssetAsync("front", PostRig.Now, default));
        var delete = await RefusedAsync(() => DeleteAsync(db, "front"));

        archive.Error.Message.Should().Be(
            "This image is in use: planned post “Nimcha”, post “Nimcha”, product “Nimcha vest”. "
                + "Take it out of there first.");
        delete.Error.Message.Should().Be(archive.Error.Message);
    }

    [Fact]
    public async Task Archive_ShouldPassWhereDeleteIsRefused_WhenOnlyAnArchivedPostShowsTheImage()
    {
        await using var db = rig.NewContext();
        await SaveAsync(db, "detail");
        var draft = await rig.Service(db).SaveDraftAsync(
            null, PostRig.Input() with { MediaIds = ["detail"] }, default);
        await new PostRepository(db).ArchiveDraftAsync(draft.Id, PostRig.Now, default);
        var assets = new AssetRepository(db);

        var refused = await RefusedAsync(() => DeleteAsync(db, "detail"));
        var archived = await assets.ArchiveAssetAsync("detail", PostRig.Now, default);

        refused.Error.Message.Should().Be("This image is in use: post “Nimcha”. Archive it instead: they keep it.");
        archived.ArchivedAt.Should().Be(PostRig.Now);
        (await IdsAsync(assets, new AssetFilterModel())).Should().Equal("front");
        (await IdsAsync(assets, new AssetFilterModel { IsArchived = true })).Should().Equal("detail");
        (await assets.RestoreAssetAsync("detail", default)).ArchivedAt.Should().BeNull();
        (await IdsAsync(assets, new AssetFilterModel { Role = "detail" })).Should().Equal("detail");
        (await IdsAsync(assets, new AssetFilterModel { SearchText = "FRONT" })).Should().Equal("front");
    }

    [Theory]
    [InlineData("SAMARKAND", "lining")]
    [InlineData("  atelier photo ", "lining")]
    [InlineData("Fabric", "lining")]
    [InlineData("lining.PNG", "lining")]
    [InlineData("100%", "sleeve")]
    [InlineData("100_", null)]
    [InlineData("provenance", null)]
    public async Task Search_ShouldMatchTheNameSourceNoteAndType_InAnyLetterCase(string searchText, string? expected)
    {
        await using var db = rig.NewContext();
        await rig.Assets(db).SaveAsync(
            PostRig.Png, "lining.png", "Atelier photo, Samarkand", "fabric", default, "lining");
        await rig.Assets(db).SaveAsync(
            PostRig.Png, "sleeve.png", "Shown at 100% scale", "detail", default, "sleeve");

        var found = await IdsAsync(new AssetRepository(db), new AssetFilterModel { SearchText = searchText });

        found.Should().Equal(expected is null ? [] : [expected]);
    }

    [Theory]
    [InlineData(GenerationJobType.Image, """{"referenceAssetIds":["reference"]}""", "waiting image job")]
    [InlineData(GenerationJobType.Card, """{"recipe":{"hero":{"assetId":"reference"}}}""", "waiting card job")]
    [InlineData(GenerationJobType.Card, """{"recipe":{"fabric":{"assetId":"reference"}}}""", "waiting card job")]
    public async Task Delete_ShouldBeRefused_WhenAWaitingJobReadsTheImage(
        GenerationJobType kind, string payloadJson, string user)
    {
        await using var db = rig.NewContext();
        await SaveAsync(db, "reference");
        await new GenerationJobRepository(db).EnqueueAsync(
            new GenerationJobModel("job", kind, "local", "Coat on a beach", null, GenerationJobStatus.Queued,
                PostRig.Now, [], null),
            payloadJson, null, default);

        var refused = await RefusedAsync(() => DeleteAsync(db, "reference"));

        refused.Error.Message.Should().Be(
            $"This image is in use: {user} “Coat on a beach”. Take it out of there first.");
    }

    [Fact]
    public async Task Save_ShouldKeepTheFirst_WhenTheSameIdIsStoredTwiceAtOnce()
    {
        await using var first = rig.NewContext();
        await using var second = rig.NewContext();

        var both = await Task.WhenAll(SaveAsync(first, "twice"), SaveAsync(second, "twice"));

        both.Select(x => (x.Id, x.Sha256)).Distinct().Should().ContainSingle();
        await RefusedAsync(() => rig.Assets(first).SaveAsync(
            [.. PostRig.Png, 0], "other.png", "Test", "detail", default, "twice"));
    }

    private Task<AssetModel> SaveAsync(OcharoMarketingDbContext db, string id) =>
        rig.Assets(db).SaveAsync(PostRig.Png, id + ".png", "Test", "detail", default, id);

    private async Task DeleteAsync(OcharoMarketingDbContext db, string id) =>
        await new AssetDeleteCommandHandler(
            new AssetRepository(db), rig.Blobs(), NullLogger<AssetDeleteCommandHandler>.Instance)
            .HandleAsync(new AssetDeleteCommand { Id = id }, default);

    private static async Task<IEnumerable<string>> IdsAsync(AssetRepository assets, AssetFilterModel filter) =>
        (await assets.GetAssetPageAsync(filter, PostRig.Page(1, 10), default)).Items.Select(x => x.Id);

    private static async Task<AppException> RefusedAsync(Func<Task> action, int status = 409)
    {
        var refused = (await FluentActions.Awaiting(action).Should().ThrowExactlyAsync<AppException>()).Which;
        ErrorStatus.Of(refused).Should().Be(status);
        return refused;
    }
}
