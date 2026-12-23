using AwesomeAssertions;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Application.Providers.Enums;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>An archived post is not authorized for delivery, whichever of the two comes first.</summary>
public sealed class ArchivedPostQueueTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Queue_ShouldRefuse_WhenThePostWasArchived(bool isArchivedFirst)
    {
        await using var db = harness.Database.NewContext();
        var plan = await UnsentAsync(db);
        if (isArchivedFirst) await ArchiveAsync(plan);
        else harness.Assets.Script.Enqueue(_ => ArchiveAsync(plan));
        await using var queueing = harness.Database.NewContext();

        var refused = await FluentActions.Awaiting(() => harness.QueueAsync(queueing, plan))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(409);
        refused.Which.Message.Should().Contain("archived");
        await harness.Service(db).ProcessNextAsync(default);
        harness.Telegram.Requests.Should().HaveCount(1, "only the attempt before the archive reached the provider");
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Held);
    }

    /// <summary>Leaves a post an operator found unsent, so it may be archived and queued again.</summary>
    private async Task<ScheduleModel> UnsentAsync(Persistence.OcharoMarketingDbContext db)
    {
        var plan = await harness.DueAsync(db);
        harness.Telegram.Answer(BrokerOutcome.Ambiguous, "Unclear.");
        await harness.Service(db).ProcessNextAsync(default);
        var operation = await harness.OperationAsync(plan.Id);
        await harness.ConfirmAsync(db, plan.Id, new(operation.Id, ConfirmedOutcomeType.NotSent));
        return plan;
    }

    private async Task ArchiveAsync(ScheduleModel plan)
    {
        await using var db = harness.Database.NewContext();
        await new PostRepository(db).ArchiveDraftAsync(plan.DraftId, harness.Clock.GetUtcNow(), default);
    }
}
