using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Persistence.Posts.Repositories;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Posts;

/// <summary>Drafts made together land together.</summary>
public sealed class DraftRangeTests : IAsyncLifetime
{
    /// <summary>A post the database refuses: its text holds a character no JSON column takes.</summary>
    private static readonly DraftInput Unstorable = PostRig.Input() with { Caption = "Nim\0cha" };

    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task CreateDraftRange_ShouldSaveEveryDraftWithItsFirstRevision()
    {
        await using var db = rig.NewContext();

        var drafts = await rig.Service(db).CreateDraftRangeAsync([PostRig.Input(), PostRig.Input()], default);

        var posts = new PostRepository(db);
        (await posts.GetDraftsAsync(default)).Select(x => x.Id).Should().BeEquivalentTo(drafts.Select(x => x.Id));
        (await posts.FindRevisionAsync(drafts[1].Id, 1, default)).Should().NotBeNull();
    }

    [Fact]
    public async Task CreateDraftRange_ShouldSaveNone_WhenTheDatabaseRefusesOne()
    {
        await using var db = rig.NewContext();

        await FluentActions
            .Awaiting(() => rig.Service(db).CreateDraftRangeAsync([PostRig.Input(), Unstorable], default))
            .Should().ThrowAsync<DbUpdateException>();

        (await new PostRepository(db).GetDraftsAsync(default)).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveDraft_ShouldSaveOnlyTheNextDraft_WhenTheDatabaseRefusedOne()
    {
        await using var db = rig.NewContext();
        var service = rig.Service(db);
        await FluentActions.Awaiting(() => service.SaveDraftAsync(null, Unstorable, default))
            .Should().ThrowAsync<DbUpdateException>();

        var next = await service.SaveDraftAsync(null, PostRig.Input(), default);

        (await new PostRepository(db).GetDraftsAsync(default)).Should().ContainSingle().Which.Id.Should().Be(next.Id);
    }
}
