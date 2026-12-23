using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Providers.Brokers;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A due post goes out once, within its allowed lateness, or not at all.</summary>
public sealed class DeliveryTimingTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task ProcessNext_ShouldHoldEveryPost_WhenItIsLaterThanTheMaximumLateness()
    {
        await using var db = harness.Database.NewContext();
        var first = await harness.DueAsync(db);
        var second = await harness.DueAsync(db);
        harness.Clock.Advance(TimeSpan.FromDays(2));

        while (await harness.Service(db).ProcessNextAsync(default)) { }

        harness.Telegram.Requests.Should().BeEmpty();
        foreach (var plan in new[] { first, second })
        {
            var operation = await harness.OperationAsync(plan.Id);
            operation.Status.Should().Be(PublicationStatus.Held);
            operation.Message.Should().StartWith("Missed its slot: it was due more than 6 h ago");
            (await harness.ScheduleAsync(plan.Id)).Status.Should().Be(ScheduleStatus.Planned);
        }
    }

    [Fact]
    public async Task ProcessNext_ShouldStillSend_WhenThePostIsLateWithinTheLimit()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        harness.Clock.Advance(TimeSpan.FromHours(5));

        await harness.Service(db).ProcessNextAsync(default);

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
        harness.Telegram.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task ProcessNext_ShouldSendAfterTheRetryAfterWait_WhenTheProviderAnswers429()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        harness.Telegram.Answer(BrokerOutcome.Unavailable, "Provider asked to wait.", TimeSpan.FromSeconds(30));
        var asked = harness.Clock.GetUtcNow();

        await harness.Service(db).ProcessNextAsync(default);

        var waiting = await harness.OperationAsync(plan.Id);
        waiting.Status.Should().Be(PublicationStatus.Queued);
        waiting.Phase.Should().Be("retry_scheduled");
        waiting.NextAttemptAt.Should().BeCloseTo(asked.AddSeconds(30), TimeSpan.FromMilliseconds(1));
        waiting.DispatchStartedAt.Should().BeNull();
        waiting.Receipt.Should().BeNull();
        waiting.CanCancel.Should().BeTrue();
        (await harness.Service(db).ProcessNextAsync(default)).Should().BeFalse();
        harness.Telegram.Requests.Should().ContainSingle();

        harness.Clock.Advance(TimeSpan.FromSeconds(31));
        await harness.Service(db).ProcessNextAsync(default);

        var sent = await harness.OperationAsync(plan.Id);
        sent.Status.Should().Be(PublicationStatus.Published);
        sent.NextAttemptAt.Should().BeNull();
        harness.Telegram.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task ProcessNext_ShouldHoldAtOnce_WhenTheProviderAsksToWaitPastTheSlot()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        harness.Telegram.Answer(BrokerOutcome.Unavailable, "Provider asked to wait.", TimeSpan.FromHours(7));

        await harness.Service(db).ProcessNextAsync(default);

        var operation = await harness.OperationAsync(plan.Id);
        operation.Status.Should().Be(PublicationStatus.Held);
        operation.Message.Should().Contain("No attempt is left");
        operation.DispatchStartedAt.Should().BeNull();
    }

    [Fact]
    public async Task ProcessNext_ShouldHoldAfterTheMaximumAttempts_WhenTheProviderStaysUnreachable()
    {
        harness.Publication.CurrentValue = new() { MaximumAttempts = 3 };
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        for (var attempt = 0; attempt < 5; attempt++)
            harness.Telegram.Answer(BrokerOutcome.Unavailable, "Provider unreachable.");

        for (var pass = 0; pass < 10; pass++)
        {
            await harness.Service(db).ProcessNextAsync(default);
            harness.Clock.Advance(TimeSpan.FromMinutes(5));
        }

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Held);
        harness.Telegram.Requests.Should().HaveCount(3);
    }

    [Fact]
    public async Task ProcessNext_ShouldQueueAgain_WhenTheRealBrokerCannotConnect()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        using var refused = new HttpClient(new SocketsHttpHandler
        {
            ConnectCallback = (_, _) => throw new SocketException((int)SocketError.ConnectionRefused),
        });
        var broker = Broker(refused);

        await harness.Service(db, broker).ProcessNextAsync(default);

        var waiting = await harness.OperationAsync(plan.Id);
        waiting.Status.Should().Be(PublicationStatus.Queued);
        waiting.NextAttemptAt.Should().NotBeNull();
        harness.Clock.Advance(TimeSpan.FromMinutes(2));
        await harness.Service(db).ProcessNextAsync(default);
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
    }

    [Fact]
    public async Task ProcessNext_ShouldLeaveUnknownAndNeverRepeat_WhenTheConnectionBreaksAfterTheRequest()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        using var handler = new BreaksAfterTheRequest();
        using var client = new HttpClient(handler);

        await harness.Service(db, Broker(client)).ProcessNextAsync(default);
        harness.Clock.Advance(TimeSpan.FromHours(1));
        await harness.Service(db, Broker(client)).ProcessNextAsync(default);

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Unknown);
        handler.Requests.Should().Be(1);
    }

    [Fact]
    public async Task ProcessNext_ShouldResumeFromTheUpload_WhenXAsksToWaitBeforeThePost()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db, ChannelType.X);
        var upload = new ProviderReceipt("x", "media_uploaded", "101");
        harness.X.Script.Enqueue((_, _) => Task.FromResult(new SocialPublishResult(
            BrokerOutcome.Unavailable, "x", "http_429", "Wait.", upload, TimeSpan.FromMinutes(1))));

        await harness.Service(db).ProcessNextAsync(default);
        harness.Clock.Advance(TimeSpan.FromMinutes(2));
        await harness.Service(db).ProcessNextAsync(default);

        harness.X.Requests.Should().HaveCount(2);
        harness.X.Requests[0].ResumeReceipt.Should().BeNull();
        harness.X.Requests[1].ResumeReceipt!.ExternalId.Should().Be("101");
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
    }

    [Fact]
    public async Task ProcessNext_ShouldSendLater_WhenTheFileStoreIsBrieflyUnavailable()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        harness.Assets.Script.Enqueue(
            _ => throw new AppException(MarketingErrors.Unavailable("Files is unavailable.")));

        await harness.Service(db).ProcessNextAsync(default);

        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Queued);
        harness.Telegram.Requests.Should().BeEmpty();
        harness.Clock.Advance(TimeSpan.FromMinutes(2));
        await harness.Service(db).ProcessNextAsync(default);
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
        harness.Telegram.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task ProcessNext_ShouldHold_WhenTheArtworkIsGoneForGood()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        harness.Assets.Script.Enqueue(_ => throw new AppException(MarketingErrors.NotFound("The file is gone.")));

        await harness.Service(db).ProcessNextAsync(default);

        var operation = await harness.OperationAsync(plan.Id);
        operation.Status.Should().Be(PublicationStatus.Held);
        operation.Message.Should().Be("The file is gone.");
    }

    [Fact]
    public async Task ProcessNext_ShouldReturnThePostToTheQueue_WhenTheHostStopsBeforeDispatch()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        using var stopping = new CancellationTokenSource();
        harness.Assets.Script.Enqueue(async ct => { await stopping.CancelAsync(); ct.ThrowIfCancellationRequested(); });

        await FluentActions.Awaiting(() => harness.Service(db).ProcessNextAsync(stopping.Token))
            .Should().ThrowAsync<OperationCanceledException>();

        var released = await harness.OperationAsync(plan.Id);
        released.Status.Should().Be(PublicationStatus.Queued);
        (await harness.ScheduleAsync(plan.Id)).Status.Should().Be(ScheduleStatus.Queued);
        // The next start needs no wait for the old lease.
        await using var restarted = harness.Database.NewContext();
        (await harness.Service(restarted).ProcessNextAsync(default)).Should().BeTrue();
        (await harness.OperationAsync(plan.Id)).Status.Should().Be(PublicationStatus.Published);
    }

    [Fact]
    public async Task ProcessNext_ShouldKeepTheReceipt_WhenTheHostStopsDuringTheSend()
    {
        await using var db = harness.Database.NewContext();
        var plan = await harness.DueAsync(db);
        using var stopping = new CancellationTokenSource();
        harness.Telegram.Script.Enqueue(async (request, ct) =>
        {
            await stopping.CancelAsync();
            ct.IsCancellationRequested.Should().BeFalse();
            return new(BrokerOutcome.Succeeded, "telegram", "published", "Accepted.", new(
                "telegram",
                "published",
                "77",
                new Dictionary<string, string> { ["chat_id"] = request.DestinationId }));
        });

        await harness.Service(db).ProcessNextAsync(stopping.Token);

        var operation = await harness.OperationAsync(plan.Id);
        operation.Status.Should().Be(PublicationStatus.Published);
        operation.Receipt!.ExternalId.Should().Be("77");
    }

    [Theory]
    [InlineData(ChannelType.Telegram, true, 1010, true)]
    [InlineData(ChannelType.Telegram, true, 1004, false)]
    [InlineData(ChannelType.X, false, 262, true)]
    [InlineData(ChannelType.X, false, 240, false)]
    public async Task Queue_ShouldCountTheCaptionAsTheProviderDoes(
        ChannelType channel,
        bool photo,
        int length,
        bool refused)
    {
        // Ten emoji end the text: one rune each, two units on Telegram and a weight of two on X.
        var caption = new string('a', length - 10) + string.Concat(Enumerable.Repeat("😀", 10));
        if (channel == ChannelType.Telegram) caption += string.Concat(Enumerable.Repeat("😀", 5));
        if (channel == ChannelType.X) caption += string.Concat(Enumerable.Repeat("😀", 5));
        await using var db = harness.Database.NewContext();
        var plan = await harness.PlanAsync(db, channel, caption, photo);

        var queue = () => harness.QueueAsync(db, plan);

        if (refused) (await queue.Should().ThrowExactlyAsync<AppException>()).Which.Message.Should().Contain("limit");
        else (await queue()).Status.Should().Be(PublicationStatus.Queued);
    }

    private static TelegramSocialPublishingBroker Broker(HttpClient client) => new(client, new()
    {
        Enabled = true,
        BotToken = "fake-local-only",
        BotId = "123",
        DestinationChatId = "-1001",
    });

    private sealed class BreaksAfterTheRequest : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests++;
            await request.Content!.CopyToAsync(Stream.Null, cancellationToken);
            throw new HttpRequestException(HttpRequestError.ResponseEnded, "ended", null, HttpStatusCode.OK);
        }
    }
}
