using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AwesomeAssertions;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Infrastructure.Providers;
using OcharoMarketing.Infrastructure.Providers.Brokers;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Providers;

/// <summary>What a failed provider call proves: nothing was sent, wait, refused or unknown.</summary>
public sealed class ProviderDeliveryOutcomeTests
{
    private const string Secret = "123:fake_secret";
    private static readonly CancellationToken Token = CancellationToken.None;

    [Fact]
    public async Task Publish_ShouldReportNothingSent_WhenTheHostRefusesTheConnection()
    {
        using var client = Over((_, _) => throw new SocketException((int)SocketError.ConnectionRefused));

        var result = await Telegram(client).PublishAsync(Request(), Token);

        result.Outcome.Should().Be(BrokerOutcome.Unavailable);
        result.Code.Should().Be("not_sent");
    }

    [Fact]
    public async Task Publish_ShouldReportNothingSent_WhenTheNameDoesNotResolve()
    {
        using var client = Over((_, _) => throw new SocketException((int)SocketError.HostNotFound));

        (await Telegram(client).PublishAsync(Request(), Token)).Outcome.Should().Be(BrokerOutcome.Unavailable);
    }

    [Fact]
    public async Task Publish_ShouldReportNothingSent_WhenTheConnectionTimesOut()
    {
        using var client = Over(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return Stream.Null; });
        client.Timeout = TimeSpan.FromMilliseconds(200);

        (await Telegram(client).PublishAsync(Request(), Token)).Outcome.Should().Be(BrokerOutcome.Unavailable);
    }

    [Fact]
    public async Task Publish_ShouldReportNothingSent_WhenTheTlsHandshakeFails()
    {
        using var client = Over((_, _) =>
            ValueTask.FromResult<Stream>(new HalfOpenStream("this is not a TLS server"u8.ToArray())));

        (await Telegram(client).PublishAsync(Request(), Token)).Outcome.Should().Be(BrokerOutcome.Unavailable);
    }

    [Theory]
    [InlineData(HttpRequestError.ResponseEnded)]
    [InlineData(HttpRequestError.ConnectionError)]
    [InlineData(HttpRequestError.Unknown)]
    public async Task Publish_ShouldStayUnknown_WhenAnyOfTheRequestWasWritten(HttpRequestError error)
    {
        using var client = new HttpClient(new ScriptedHandler(async (request, ct) =>
        {
            await request.Content!.CopyToAsync(Stream.Null, ct);
            throw new HttpRequestException(error, "fake_secret");
        }));

        var result = await Telegram(client).PublishAsync(Request(), Token);

        result.Outcome.Should().Be(BrokerOutcome.Ambiguous);
        result.Message.Should().NotContain("fake_secret");
    }

    [Theory]
    [InlineData("Retry-After", "30", "{}", 30)]
    [InlineData(null, null, "{\"ok\":false,\"error_code\":429,\"parameters\":{\"retry_after\":35}}", 35)]
    [InlineData(null, null, "not json", null)]
    [InlineData(null, null, "{\"parameters\":{\"retry_after\":-4}}", null)]
    public async Task Publish_ShouldCarryTheWaitTheProviderAskedFor_WhenItAnswers429(
        string? header,
        string? value,
        string body,
        int? seconds)
    {
        using var client = Answering(HttpStatusCode.TooManyRequests, body, header, value);

        var result = await Telegram(client).PublishAsync(Request(), Token);

        result.Outcome.Should().Be(BrokerOutcome.Unavailable);
        result.Code.Should().Be("http_429");
        result.RetryAfter.Should().Be(seconds is null ? null : TimeSpan.FromSeconds(seconds.Value));
    }

    [Fact]
    public async Task Publish_ShouldWaitUntilTheResetTime_WhenXNamesNoRetryAfter()
    {
        var reset = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var client = Answering(HttpStatusCode.TooManyRequests, "{}", "x-rate-limit-reset", reset);

        var result = await X(client).PublishAsync(Request("123"), Token);

        result.RetryAfter.Should().BeCloseTo(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Publish_ShouldReturnTheUpload_WhenXAsksToWaitBeforeThePost()
    {
        using var client = new HttpClient(new ScriptedHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath.EndsWith("/media/upload")
                ? Reply(HttpStatusCode.OK, "{\"data\":{\"id\":\"101\",\"expires_after_secs\":3600}}")
                : Reply(HttpStatusCode.TooManyRequests, "{}"))));
        var image = new SocialMediaAsset([137, 80, 78, 71], "image/png");

        var result = await X(client).PublishAsync(Request("123") with { Media = [image] }, Token);

        result.Outcome.Should().Be(BrokerOutcome.Unavailable);
        result.Receipt!.Stage.Should().Be("media_uploaded");
        result.Receipt.ExternalId.Should().Be("101");
    }

    [Theory]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(408)]
    [InlineData(429)]
    public async Task Verify_ShouldProveNothing_WhenTheProviderDoesNotAnswer(int status)
    {
        using var client = Answering((HttpStatusCode)status, "{}");

        var telegram = await new TelegramAccountVerificationBroker(client, TelegramOptions())
            .VerifyAsync(new("-100123", "123"), Token);
        var x = await new XAccountVerificationBroker(client, XOptions()).VerifyAsync(new("123", "123"), Token);

        telegram.Outcome.Should().Be(BrokerOutcome.Unavailable);
        x.Outcome.Should().Be(BrokerOutcome.Unavailable);
    }

    [Theory]
    [InlineData(1025, true, false)]
    [InlineData(1024, true, true)]
    [InlineData(4097, false, false)]
    public async Task Publish_ShouldCountAnEmojiAsTelegramDoes(int units, bool photo, bool isSent)
    {
        using var client = Answering(HttpStatusCode.OK, "{}");
        var caption = string.Concat(Enumerable.Repeat("😀", units / 2)) + new string('a', units % 2);
        SocialMediaAsset[] media = photo ? [new([137, 80, 78, 71], "image/png")] : [];

        var result = await Telegram(client).PublishAsync(Request() with { Text = caption, Media = media }, Token);

        result.Code.Should().Be(isSent ? "missing_receipt" : "text_too_long");
    }

    [Fact]
    public async Task Publish_ShouldCountALinkAsXDoes()
    {
        using var client = Answering(HttpStatusCode.OK, "{\"data\":{\"id\":\"201\"}}");
        var link = "https://ocharo.example/" + new string('a', 400);

        var linked = await X(client).PublishAsync(Request("123") with { Text = "New vest " + link }, Token);
        var heavy = await X(client).PublishAsync(
            Request("123") with { Text = string.Concat(Enumerable.Repeat("😀", 141)) },
            Token);

        linked.Outcome.Should().Be(BrokerOutcome.Succeeded);
        heavy.Code.Should().Be("invalid_text");
    }

    [Fact]
    public async Task ProviderHandler_ShouldWriteNoSpan_WhenTheAddressCarriesTheToken()
    {
        using var server = new HttpListener();
        var port = FreePort();
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        var traces = new List<string?>();
        var serving = Task.Run(async () =>
        {
            for (var call = 0; call < 2; call++)
            {
                var context = await server.GetContextAsync();
                lock (traces) traces.Add(context.Request.Headers["traceparent"]);
                context.Response.Close();
            }
        });
        var spans = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = span => { lock (spans) spans.Add(string.Join(' ', span.TagObjects)); },
        };
        ActivitySource.AddActivityListener(listener);
        using var parent = new Activity("publication").Start();
        var address = $"http://127.0.0.1:{port}/bot{Secret}/getMe";

        using (var traced = new HttpClient(new SocketsHttpHandler()))
            (await traced.GetAsync(address)).Dispose();
        using (var client = new HttpClient(ProviderHttpHandlerFactory.Create()))
            (await client.GetAsync(address)).Dispose();
        await serving;

        // The runtime's own handler proves the listener works: it is the one span that names the token.
        spans.Count(span => span.Contains(Secret)).Should().Be(1);
        traces[0].Should().NotBeNull();
        traces[1].Should().BeNull();
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private static HttpClient Over(Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> connect) =>
        new(new SocketsHttpHandler { ConnectCallback = connect });

    private static HttpClient Answering(HttpStatusCode status, string body, string? header = null, string? value = null)
        => new(new ScriptedHandler(async (request, ct) =>
        {
            if (request.Content is not null) await request.Content.CopyToAsync(Stream.Null, ct);
            var reply = Reply(status, body);
            if (header is not null) reply.Headers.Add(header, value);
            return reply;
        }));

    private static HttpResponseMessage Reply(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static TelegramProviderOptions TelegramOptions() =>
        new() { Enabled = true, BotToken = Secret, BotId = "123", DestinationChatId = "-100123" };

    private static XProviderOptions XOptions() => new() { Enabled = true, AccessToken = "fake_secret", UserId = "123" };

    private static TelegramSocialPublishingBroker Telegram(HttpClient client) => new(client, TelegramOptions());

    private static XSocialPublishingBroker X(HttpClient client) => new(client, XOptions());

    private static SocialPublishRequest Request(string destination = "-100123") =>
        new(destination, "Approved", SaveCheckpointAsync: (_, _) => Task.CompletedTask, AccountId: "123");

    private sealed class ScriptedHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            answer(request, ct);
    }

    /// <summary>Swallows writes and answers fixed bytes, as a server that speaks no TLS does.</summary>
    private sealed class HalfOpenStream(byte[] answer) : MemoryStream(answer)
    {
        public override bool CanWrite => true;
        public override void Write(byte[] buffer, int offset, int count) { }
        public override void Write(ReadOnlySpan<byte> buffer) { }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            Task.CompletedTask;
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => default;
    }
}
