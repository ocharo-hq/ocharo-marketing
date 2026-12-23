using AwesomeAssertions;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Application.Providers.Enums;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Mediator.Result;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>An operator settles a delivery whose outcome no provider can prove.</summary>
public sealed class PublicationConfirmationTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Confirm_ShouldPublishWithTheOperatorsReceipt_WhenThePostIsOnTheChannel()
    {
        await using var db = harness.Database.NewContext();
        var (plan, operation) = await UnknownAsync(db);
        operation.CanConfirm.Should().BeTrue();

        var answer = Of(await harness.ConfirmAsync(
            db,
            plan.Id,
            new(operation.Id, ConfirmedOutcomeType.Sent, "https://t.me/ocharo_test/71?single")));

        answer.Status.Should().Be(PublicationStatus.Published);
        var stored = await harness.OperationAsync(plan.Id);
        stored.Receipt!.ExternalId.Should().Be("71");
        stored.Receipt.RelatedIds!["chat_id"].Should().Be("-1001");
        stored.Receipt.Confirmation.Should().Be(new ReceiptConfirmation(
            ConfirmedOutcomeType.Sent,
            "operator-sub",
            harness.Clock.GetUtcNow(),
            "https://t.me/ocharo_test/71"));
        var schedule = await harness.ScheduleAsync(plan.Id);
        schedule.Status.Should().Be(ScheduleStatus.Published);
        schedule.ExternalId.Should().Be("71");
    }

    [Fact]
    public async Task Confirm_ShouldLetThePostQueueAndGoOutOnce_WhenItWasNeverSent()
    {
        await using var db = harness.Database.NewContext();
        var (plan, operation) = await UnknownAsync(db);

        var answer = Of(await harness.ConfirmAsync(db, plan.Id, new(operation.Id, ConfirmedOutcomeType.NotSent)));

        answer.Status.Should().Be(PublicationStatus.Held);
        answer.CanQueueAgain.Should().BeTrue();
        answer.Receipt!.Confirmation!.ConfirmedBy.Should().Be("operator-sub");
        (await harness.ScheduleAsync(plan.Id)).Status.Should().Be(ScheduleStatus.Planned);
        // Settling alone sends nothing.
        (await harness.Service(db).ProcessNextAsync(default)).Should().BeFalse();

        var again = await harness.QueueAsync(db, plan);
        await harness.Service(db).ProcessNextAsync(default);

        var sent = await harness.OperationAsync(plan.Id);
        sent.Id.Should().Be(again.Id);
        sent.Status.Should().Be(PublicationStatus.Published);
        var prior = sent.PriorAttempts.Should().ContainSingle().Which;
        prior.OperationId.Should().Be(operation.Id);
        prior.Receipt!.Confirmation!.Outcome.Should().Be(ConfirmedOutcomeType.NotSent);
        harness.Telegram.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task Queue_ShouldRefuseAnUnsentPost_WhenItIsLaterThanTheMaximumLateness()
    {
        await using var db = harness.Database.NewContext();
        var (plan, operation) = await UnknownAsync(db);
        Of(await harness.ConfirmAsync(db, plan.Id, new(operation.Id, ConfirmedOutcomeType.NotSent)));
        harness.Clock.Advance(TimeSpan.FromHours(7));

        await FluentActions.Awaiting(() => harness.QueueAsync(db, plan)).Should().ThrowExactlyAsync<AppException>();

        (await harness.OperationAsync(plan.Id)).Id.Should().Be(operation.Id);
    }

    [Fact]
    public async Task Confirm_ShouldAnswerTheSameOperation_WhenItIsRepeated()
    {
        await using var db = harness.Database.NewContext();
        var (plan, operation) = await UnknownAsync(db);
        var input = new ConfirmPublicationInput(operation.Id, ConfirmedOutcomeType.Sent, "71");

        var first = Of(await harness.ConfirmAsync(db, plan.Id, input));
        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = Of(await harness.ConfirmAsync(db, plan.Id, input, "another-sub"));

        second.Receipt!.Confirmation.Should().Be(first.Receipt!.Confirmation);
        await RefusedAsync(db, plan.Id, new(operation.Id, ConfirmedOutcomeType.NotSent), 409);
        await RefusedAsync(db, plan.Id, new(operation.Id, ConfirmedOutcomeType.Sent, "72"), 409);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("the last one")]
    [InlineData("https://t.me/c/999/71")]
    [InlineData("https://t.me/another_channel/71")]
    [InlineData("https://example.com/ocharo_test/71")]
    public async Task Confirm_ShouldRefuseASentPost_WhenItsAddressNamesNoPostOfTheChannel(string? post)
    {
        await using var db = harness.Database.NewContext();
        var (plan, operation) = await UnknownAsync(db);

        await RefusedAsync(db, plan.Id, new(operation.Id, ConfirmedOutcomeType.Sent, post), 400);

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Unknown);
    }

    [Fact]
    public async Task Confirm_ShouldRefuse_WhenTheOperationIsNotUnknownOrNobodyIsSignedIn()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.PlanAsync(db);
        await RefusedAsync(db, plan.Id, new("none", ConfirmedOutcomeType.NotSent), 404);
        var queued = await harness.QueueAsync(db, plan);

        await RefusedAsync(db, plan.Id, new(queued.Id, ConfirmedOutcomeType.NotSent), 409);
        var anonymous = await harness.ConfirmAsync(
            db,
            plan.Id,
            new(queued.Id, ConfirmedOutcomeType.NotSent),
            operatorId: null);

        Status(anonymous).Should().Be(401);
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Queued);
    }

    [Fact]
    public async Task Confirm_ShouldBindTheReceiptToTheAccount_WhenThePostIsOnX()
    {
        await using var db = harness.Database.NewContext();
        var (plan, operation) = await UnknownAsync(db, ChannelType.X);

        Of(await harness.ConfirmAsync(
            db,
            plan.Id,
            new(operation.Id, ConfirmedOutcomeType.Sent, "https://x.com/ocharo/status/9001")));

        var receipt = (await harness.OperationAsync(plan.Id)).Receipt!;
        receipt.ExternalId.Should().Be("9001");
        receipt.Stage.Should().Be("published");
        receipt.RelatedIds.Should().Contain("account_id", "456").And.Contain("post_id", "9001");
    }

    [Fact]
    public async Task Confirm_ShouldRefuseAnotherAccountsPost_WhenThePostIsOnX()
    {
        await using var db = harness.Database.NewContext();
        var (plan, operation) = await UnknownAsync(db, ChannelType.X);
        var foreign = new ConfirmPublicationInput(
            operation.Id,
            ConfirmedOutcomeType.Sent,
            "https://x.com/another_account/status/9001");

        await RefusedAsync(db, plan.Id, foreign, 400);

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Unknown);
    }

    [Fact]
    public async Task Confirm_ShouldTakeTheChannelsPresentName_WhenItWasRenamedOrUnknownAtTheQueue()
    {
        harness.TelegramVerifier.Username = null;
        await using var db = harness.Database.NewContext();
        var (plan, operation) = await UnknownAsync(db);
        var input = new ConfirmPublicationInput(operation.Id, ConfirmedOutcomeType.Sent, "https://t.me/ocharo_new/71");
        await RefusedAsync(db, plan.Id, input, 400);
        harness.TelegramVerifier.Username = "Ocharo_New";
        await harness.Service(db).VerifyAsync("telegram", default);

        var answer = Of(await harness.ConfirmAsync(db, plan.Id, input));

        answer.Receipt!.ExternalId.Should().Be("71");
    }

    /// <summary>Sends a post whose outcome the provider leaves unclear.</summary>
    private async Task<(ScheduleModel Plan, PublicationOperationModel Operation)> UnknownAsync(
        OcharoMarketingDbContext db,
        ChannelType channel = ChannelType.Telegram)
    {
        var plan = await harness.DueAsync(db, channel);
        (channel == ChannelType.X ? harness.X : harness.Telegram).Answer(BrokerOutcome.Ambiguous, "Unclear.");
        await harness.Service(db).ProcessNextAsync(default);
        var operation = await harness.OperationAsync(plan.Id);
        operation.Status.Should().Be(PublicationStatus.Unknown);
        return (plan, operation);
    }

    private async Task RefusedAsync(
        OcharoMarketingDbContext db,
        string scheduleId,
        ConfirmPublicationInput input,
        int status)
    {
        int? answered;
        try { answered = Status(await harness.ConfirmAsync(db, scheduleId, input)); }
        catch (AppException exception) { answered = ErrorStatus.Of(exception); }
        answered.Should().Be(status);
    }

    private static PublicationOperationModel Of(AppResult<PublicationOperationModel> result) =>
        result.Match(ok => ok.Data, fail => throw fail.Error.ToException());

    private static int? Status(AppResult<PublicationOperationModel> result) =>
        result.Match(_ => (int?)null, fail => ErrorStatus.Of(new AppException(fail.Error)));
}
