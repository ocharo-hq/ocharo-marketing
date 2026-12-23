using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Posts;

/// <summary>Archive, restore, delete and duplicate of a post, and what holds one back.</summary>
public sealed class DraftLifecycleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset At = new(2026, 12, 25, 14, 0, 0, TimeSpan.Zero);
    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task Archive_ShouldTakeThePostOffTheListAndRefuseEdits_UntilItIsRestored()
    {
        var draft = await rig.ApprovedAsync();
        await using var db = rig.NewContext();
        var posts = new PostRepository(db);

        var archived = await posts.ArchiveDraftAsync(draft.Id, PostRig.Now, default);

        archived.ArchivedAt.Should().Be(PostRig.Now);
        (await posts.GetDraftsAsync(default)).Should().BeEmpty();
        (await PageAsync(posts, true)).Should().Equal(draft.Id);
        await RefusedAsync(() => rig.Service(db).SaveDraftAsync(
            draft.Id, PostRig.Input() with { ExpectedRevision = 1 }, default));
        await RefusedAsync(() => rig.Service(db).ScheduleAsync(
            draft.Id, new ScheduleInput(1, draft.Channels[0], At), default));

        (await posts.RestoreDraftAsync(draft.Id, default)).ArchivedAt.Should().BeNull();
        (await PageAsync(posts, false)).Should().Equal(draft.Id);
        await rig.PlannedAsync(draft, At);
    }

    [Fact]
    public async Task ArchiveAndDelete_ShouldNameThePlan_WhenOneUsesThePost()
    {
        var draft = await rig.ApprovedAsync();
        var plan = await rig.PlannedAsync(draft, At);
        await using var db = rig.NewContext();
        var posts = new PostRepository(db);

        var held = await RefusedAsync(() => posts.ArchiveDraftAsync(draft.Id, PostRig.Now, default));
        await RefusedAsync(() => posts.DeleteDraftAsync(draft.Id, default));

        held.Error.Message.Should().Be(
            "A telegram plan for 25 December 2026, 19:00 (Tashkent, planned) uses this post. Cancel that plan first.");
        await posts.CancelScheduleAsync(plan.Id, At, default);
        await posts.DeleteDraftAsync(draft.Id, default);
        (await posts.FindDraftAsync(draft.Id, default)).Should().BeNull();
        (await db.DraftRevisions.CountAsync(x => x.DraftId == draft.Id)).Should().Be(0);
        await RefusedAsync(() => posts.DeleteDraftAsync(draft.Id, default), 404);
    }

    [Fact]
    public async Task Archive_ShouldPass_WhenThePlanIsOverAndNobodyQueuedIt()
    {
        var draft = await rig.ApprovedAsync();
        await rig.PlannedAsync(draft, At);
        await using var db = rig.NewContext();
        var posts = new PostRepository(db);

        await posts.ArchiveDraftAsync(draft.Id, At.AddDays(1), default);

        // The plan stays in the calendar with its title, so the post itself may not be deleted.
        (await posts.GetSchedulesAsync(default)).Should().ContainSingle().Which.DraftTitle.Should().Be("Nimcha");
        await RefusedAsync(() => posts.DeleteDraftAsync(draft.Id, default));
    }

    [Fact]
    public async Task Duplicate_ShouldStartANewUnapprovedDraft_WhateverTheSourceBecame()
    {
        var title = new string('a', 151) + "\U0001F337";
        var draft = await rig.ApprovedAsync(PostRig.Input() with { Title = title });
        await using var db = rig.NewContext();
        await new PostRepository(db).ArchiveDraftAsync(draft.Id, PostRig.Now, default);

        var copy = await rig.Service(db).DuplicateAsync(draft.Id, default);

        copy.Id.Should().NotBe(draft.Id);
        copy.Should().BeEquivalentTo(
            draft with { Status = DraftStatus.Draft, ApprovedRevision = null },
            options => options.Excluding(x => x.Id).Excluding(x => x.Title));
        // "Copy of " leaves room for half of the emoji, so none of it stays.
        copy.Title.Should().Be("Copy of " + new string('a', 151));
        await RefusedAsync(() => rig.Service(db).DuplicateAsync("unknown", default), 404);
    }

    [Fact]
    public async Task Page_ShouldFilterSearchAndCount_WhenThereAreMorePosts()
    {
        await using var db = rig.NewContext();
        for (var index = 1; index <= 3; index++)
        {
            await rig.Service(db).SaveDraftAsync(null, PostRig.Input() with { Title = $"Bahor {index}%" }, default);
            rig.Clock.Advance(TimeSpan.FromMinutes(1));
        }
        await rig.ApprovedAsync();
        var posts = new PostRepository(db);

        var page = await posts.GetDraftPageAsync(
            new DraftFilterModel { SearchText = "BAHOR" }, PostRig.Page(2, 2), default);
        var approved = await posts.GetDraftPageAsync(
            new DraftFilterModel { Status = DraftStatus.Approved }, PostRig.Page(1, 10), default);
        var literal = await posts.GetDraftPageAsync(
            new DraftFilterModel { SearchText = "2%" }, PostRig.Page(1, 10), default);

        (page.TotalCount, page.PageNumber, page.PageSize).Should().Be((3, 2, 2));
        page.Items.Should().ContainSingle().Which.Title.Should().Be("Bahor 1%");
        approved.Items.Should().ContainSingle().Which.Title.Should().Be("Nimcha");
        literal.Items.Should().ContainSingle().Which.Title.Should().Be("Bahor 2%");
    }

    [Fact]
    public async Task Save_ShouldRefuse_WhenAnImageIsGoneOrArchived()
    {
        await using var db = rig.NewContext();
        await rig.Assets(db).SaveAsync(PostRig.Png, "old.png", "Test", "detail", default, "old");
        await new AssetRepository(db).ArchiveAssetAsync("old", PostRig.Now, default);

        var archived = await RefusedAsync(() => rig.Service(db).SaveDraftAsync(
            null, PostRig.Input() with { MediaIds = ["front", "old"] }, default));
        var gone = await RefusedAsync(() => rig.Service(db).SaveDraftAsync(
            null, PostRig.Input() with { MediaIds = ["front", "gone"] }, default));

        archived.Error.Message.Should().Be("A selected image is archived. Restore it, or choose another one.");
        gone.Error.Message.Should().Be("A selected image no longer exists. Choose another one.");
    }

    private static async Task<IEnumerable<string>> PageAsync(PostRepository posts, bool isArchived)
    {
        var page = await posts.GetDraftPageAsync(
            new DraftFilterModel { IsArchived = isArchived }, PostRig.Page(1, 10), default);
        return page.Items.Select(x => x.Id);
    }

    private static async Task<AppException> RefusedAsync(Func<Task> action, int status = 409)
    {
        var refused = (await FluentActions.Awaiting(action).Should().ThrowExactlyAsync<AppException>()).Which;
        ErrorStatus.Of(refused).Should().Be(status);
        return refused;
    }
}
