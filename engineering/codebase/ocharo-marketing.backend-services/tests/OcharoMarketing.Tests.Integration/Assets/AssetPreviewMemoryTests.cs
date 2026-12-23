using System.Text;
using AwesomeAssertions;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Queries;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Infrastructure.Assets.QueryHandlers;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Tests.Integration.Posts;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Assets;

/// <summary>Previews asked for together hold one original in memory at a time.</summary>
public sealed class AssetPreviewMemoryTests : IAsyncLifetime
{
    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task Previews_ShouldReadTheNextOriginal_OnlyWhenTheOneBeforeIsMade()
    {
        await using var db = rig.NewContext();
        // Trailing bytes make each file its own and leave the picture as it is.
        foreach (var id in new[] { "first", "second", "third" })
            await rig.Assets(db).SaveAsync(
                [.. CardFixtures.Image(true).Bytes, .. Encoding.ASCII.GetBytes(id)],
                id + ".png",
                "Test",
                "detail",
                default,
                id);
        var gate = new TaskCompletionSource();
        var reads = 0;
        Task HoldAsync() { Interlocked.Increment(ref reads); return gate.Task; }

        var previews = new[] { "first", "second", "third", "third" }
            .Select(id => Task.Run(() => PreviewAsync(id, HoldAsync)))
            .ToArray();
        await Task.Delay(TimeSpan.FromSeconds(1));

        var held = Volatile.Read(ref reads);
        gate.SetResult();
        (await Task.WhenAll(previews)).Should().AllSatisfy(bytes => bytes.Should().NotBeEmpty());
        held.Should().Be(1);
        reads.Should().Be(3, "the second request for one image finds its preview made");
    }

    private async Task<byte[]> PreviewAsync(string id, Func<Task> onRead)
    {
        await using var db = rig.NewContext();
        var handler = new AssetPreviewGetQueryHandler(
            new AssetRepository(db),
            new HeldAssets(rig.Assets(db), onRead),
            rig.Blobs());
        var result = await handler.HandleAsync(new AssetPreviewGetQuery { Id = id }, default);
        return result.Match(ok => ok.Data.Bytes, fail => throw new InvalidOperationException(fail.Error.Message));
    }

    /// <summary>Reads through to the real store after telling the test an original is about to be held.</summary>
    private sealed class HeldAssets(IAssetService assets, Func<Task> onRead) : IAssetService
    {
        public async Task<PrivateAssetContent> ReadAsync(string id, CancellationToken ct)
        {
            await onRead();
            return await assets.ReadAsync(id, ct);
        }

        public Task<AssetContent> OpenAsync(string id, CancellationToken ct) => assets.OpenAsync(id, ct);

        public Task<AssetModel> SaveAsync(
            byte[] bytes,
            string fileName,
            string provenance,
            string role,
            CancellationToken ct,
            string? id = null) => assets.SaveAsync(bytes, fileName, provenance, role, ct, id);

        public Task<byte[]> ExportDraftAsync(string id, CancellationToken ct) => assets.ExportDraftAsync(id, ct);
    }
}
