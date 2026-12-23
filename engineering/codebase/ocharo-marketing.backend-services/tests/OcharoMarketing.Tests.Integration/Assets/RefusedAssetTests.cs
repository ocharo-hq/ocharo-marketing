using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Assets;

/// <summary>One image the database refuses never stops the next one of the same feed.</summary>
public sealed class RefusedAssetTests : IAsyncLifetime
{
    private readonly MarketingDatabase database = new();

    public Task InitializeAsync() => database.InitializeAsync();
    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Save_ShouldKeepTheNextImage_WhenTheDatabaseRefusedOne()
    {
        await using var db = database.NewContext();
        var assets = new AssetRepository(db);
        await FluentActions.Awaiting(() => assets.SaveAssetAsync(Asset("bad", "Feed\0"), "", default))
            .Should().ThrowAsync<DbUpdateException>();

        await assets.SaveAssetAsync(Asset("next", "Feed"), "", default);

        (await assets.FindAssetAsync("next", default)).Should().NotBeNull();
        (await assets.FindAssetAsync("bad", default)).Should().BeNull();
    }

    private static AssetModel Asset(string id, string provenance) =>
        new(id, id + ".png", "image/png", 1, new string('0', 64), provenance, "/media/" + id, "front");
}
