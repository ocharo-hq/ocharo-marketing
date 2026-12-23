using AwesomeAssertions;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Tests.Support.Core;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>Recovery never queues a post whose dispatch came between its read and its write.</summary>
public sealed class RecoveryRaceTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Recover_ShouldLeaveThePost_WhenASlowerClockJustDispatchedIt()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        var behind = harness.Clock.GetUtcNow();
        await using var slower = harness.Database.NewContext();
        var worker = DeliveryHarness.Deliveries(slower);
        var claim = await worker.ClaimDueAsync(behind, TimeSpan.FromMinutes(10), default);
        await using var faster = harness.Database.NewContext(
            new BeforeCommandInterceptor("FOR UPDATE", () => worker.MarkDispatchAsync(claim!, behind, default)));

        await DeliveryHarness.Deliveries(faster).RecoverExpiredAsync(behind.AddMinutes(11), default);

        (await harness.OperationAsync(plan.Id)).Status.Should().NotBe(PublicationStatus.Queued);
        // The next recovery reads the dispatch and leaves the post to a person.
        await DeliveryHarness.Deliveries(db).RecoverExpiredAsync(behind.AddMinutes(25), default);
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Unknown);
    }
}
