using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace OcharoBlog.Tests.E2E;

/// <summary>Each visitor address may send six enquiries a minute.</summary>
public sealed class InquiryLimitTests
{
    /// <summary>Names the socket peer a request arrives from; the test server has none of its own.</summary>
    private const string PeerHeader = "X-Test-Peer";

    private const string Route = "/api/public/inquiries";

    [Fact]
    public async Task Submit_ShouldRefuseTheSeventhEnquiry_WhenOneAddressSendsThemInAMinute()
    {
        var receiver = new AcceptingReceiver();
        await using var host = LimitedHost(receiver);
        using var client = host.Client();
        await SendSixAsync(client, "203.0.113.7");

        using var refused = await SendAsync(client, "203.0.113.7");
        var body = await refused.Content.ReadFromJsonAsync<JsonElement>();
        using var other = await SendAsync(client, "203.0.113.8");

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (refused.Headers.RetryAfter?.Delta).Should().BeGreaterThan(TimeSpan.Zero);
        (refused.Content.Headers.ContentType?.MediaType).Should().Be("application/problem+json");
        (refused.Headers.CacheControl?.NoStore).Should().BeTrue();
        body.GetProperty("status").GetInt32().Should().Be(429);
        body.GetProperty("code").GetString().Should().Be("TooManyRequests");
        body.GetProperty("detail").GetString().Should().Contain("Too many enquiries");
        body.GetProperty("instance").GetString().Should().Be(Route);
        body.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
        other.StatusCode.Should().Be(HttpStatusCode.Accepted);
        receiver.Calls.Should().Be(7);
    }

    [Fact]
    public async Task Submit_ShouldIgnoreAForwardedAddress_WhenThePeerIsNoTrustedProxy()
    {
        await using var host = LimitedHost(new AcceptingReceiver());
        using var client = host.Client();
        await SendSixAsync(client, "203.0.113.7", forwarded: "198.51.100.1");

        using var spoofed = await SendAsync(client, "203.0.113.7", forwarded: "198.51.100.2");

        spoofed.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Submit_ShouldLimitEachForwardedVisitor_WhenThePeerIsATrustedProxy()
    {
        await using var host = LimitedHost(new AcceptingReceiver());
        using var client = host.Client();
        await SendSixAsync(client, "127.0.0.1", forwarded: "198.51.100.1");

        using var same = await SendAsync(client, "127.0.0.1", forwarded: "198.51.100.1");
        using var other = await SendAsync(client, "127.0.0.1", forwarded: "198.51.100.2");

        same.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        other.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    private static async Task SendSixAsync(HttpClient client, string peer, string? forwarded = null)
    {
        for (var sent = 0; sent < 6; sent++)
        {
            using var response = await SendAsync(client, peer, forwarded);
            response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string peer, string? forwarded = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
            { Content = JsonContent.Create(new { submissionId = "test" }) };
        request.Headers.Add(PeerHeader, peer);
        if (forwarded is not null) request.Headers.Add("X-Forwarded-For", forwarded);
        return await client.SendAsync(request);
    }

    private static EditorialHost LimitedHost(HttpMessageHandler receiver) => EditorialHost.Create(
        new Dictionary<string, string?> { ["Blog:MarketingBaseUrl"] = "https://receiver.test" },
        services: collection =>
        {
            collection.AddSingleton<IStartupFilter, PeerAddress>();
            collection.AddHttpClient("ocharo-inquiries").ConfigurePrimaryHttpMessageHandler(() => receiver);
        });

    /// <summary>Sets the socket peer from <see cref="PeerHeader"/> before the host's own pipeline runs.</summary>
    private sealed class PeerAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, pipeline) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[PeerHeader].ToString(), out var peer))
                    context.Connection.RemoteIpAddress = peer;
                return pipeline(context);
            });
            next(app);
        };
    }

    private sealed class AcceptingReceiver : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)
            {
                Content = new StringContent("{\"reference\":\"receipt-42\"}"),
            });
        }
    }
}
