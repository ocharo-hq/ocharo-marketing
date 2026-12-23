using AwesomeAssertions;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Posts;

/// <summary>A repeat of a request is answered from the posts it made, by their ids alone.</summary>
public sealed class CreatedDraftsTests : IAsyncLifetime
{
    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task GetCreated_ShouldListWhatIsLeftInTheAskedOrder_AsItWasMade()
    {
        await using var db = rig.NewContext();
        var service = rig.Service(db);
        var posts = new PostRepository(db);
        var made = await service.CreateDraftRangeAsync([PostRig.Input(), PostRig.Input(), PostRig.Input()], default);
        string[] asked = [made[2].Id, made[1].Id, made[0].Id];
        await service.SaveDraftAsync(
            made[2].Id, PostRig.Input() with { Title = "Changed since", ExpectedRevision = 1 }, default);
        await posts.DeleteDraftAsync(made[1].Id, default);

        var left = await service.GetCreatedAsync(asked, default);

        left.Select(x => x.Id).Should().Equal(made[2].Id, made[0].Id);
        left[0].Should().BeEquivalentTo(made[2]);
    }

    [Fact]
    public async Task GetCreated_ShouldRefuse_WhenEveryPostWasDeleted()
    {
        await using var db = rig.NewContext();
        var service = rig.Service(db);
        var made = await service.SaveDraftAsync(null, PostRig.Input(), default);
        await new PostRepository(db).DeleteDraftAsync(made.Id, default);

        var refused = await FluentActions.Awaiting(() => service.GetCreatedAsync([made.Id], default))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(404);
    }
}
