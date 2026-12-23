using AwesomeAssertions;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A verification revokes queued posts only when it proves the account changed or lost its access.</summary>
public sealed class ConnectionVerificationTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Verify_ShouldKeepTheRevisionAndTheQueue_WhenTheIdentityIsUnchanged()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        harness.TelegramVerifier.DisplayName = "Renamed channel";

        var connection = await harness.Service(db).VerifyAsync("telegram", default);
        await harness.Service(db).ProcessNextAsync(default);

        connection.ConnectionRevision.Should().Be(1);
        connection.DisplayName.Should().Be("Renamed channel");
        connection.HeldCount.Should().Be(0);
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
    }

    [Fact]
    public async Task Verify_ShouldLeaveTheConnectionAlone_WhenTheProviderDoesNotAnswer()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        harness.TelegramVerifier.Outcome = BrokerOutcome.Unavailable;

        var refusal = await FluentActions.Awaiting(() => harness.Service(db).VerifyAsync("telegram", default))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refusal.Which).Should().Be(503);
        var stored = (await DeliveryHarness.Deliveries(db).FindConnectionAsync("telegram", default))!;
        stored.VerificationStatus.Should().Be(ConnectionVerificationStatus.Verified);
        stored.Revision.Should().Be(1);
        await harness.Service(db).ProcessNextAsync(default);
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
    }

    [Fact]
    public async Task Verify_ShouldHoldQueuedPostsAtOnceAndCountThem_WhenTheProviderRefuses()
    {
        await using var db = harness.Database.NewContext();
        var first = await harness.PlanAsync(db);
        await harness.QueueAsync(db, first);
        var second = await harness.PlanAsync(db);
        await harness.QueueAsync(db, second);
        harness.TelegramVerifier.Outcome = BrokerOutcome.Rejected;

        var refusal = await FluentActions.Awaiting(() => harness.Service(db).VerifyAsync("telegram", default))
            .Should().ThrowExactlyAsync<AppException>();

        refusal.Which.Message.Should().EndWith("2 queued posts were held.");
        foreach (var plan in new[] { first, second })
            (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Held);
    }

    [Fact]
    public async Task Verify_ShouldHoldQueuedPostsAndLetThemQueueAgain_WhenTheBindingChanged()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.PlanAsync(db);
        var earlier = await harness.QueueAsync(db, plan);
        harness.Configuration["Marketing:ConnectionRevisions:telegram"] = "2";

        var connection = await harness.Service(db).VerifyAsync("telegram", default);
        var held = await harness.OperationAsync(plan.Id);
        var again = await harness.QueueAsync(db, plan);

        connection.HeldCount.Should().Be(1);
        connection.ConnectionRevision.Should().Be(2);
        held.Status.Should().Be(PublicationStatus.Held);
        held.CanQueueAgain.Should().BeTrue();
        again.Status.Should().Be(PublicationStatus.Queued);
        again.PriorAttempts.Should().ContainSingle().Which.OperationId.Should().Be(earlier.Id);
    }
}
