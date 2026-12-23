using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace OcharoBlog.Tests.E2E;

/// <summary>The limits on every request, which count an IPv6 visitor by the /64 of their address.</summary>
/// <remarks>They set a small global policy: the host's own needs 600 requests within a minute.</remarks>
public sealed class VisitorNetworkTests
{
    private const string PeerHeader = "X-Test-Peer";

    /// <summary>The requests the test's policy lets one visitor send.</summary>
    private const int Permitted = 4;

    [Theory]
    [InlineData("2001:db8:0:1::", "2001:db8:0:2::1")]
    [InlineData("::ffff:203.0.113.", "203.0.113.200")]
    public async Task Host_ShouldRefuseTheNetwork_WhenItsAddressesTogetherPassTheLimit(string network, string other)
    {
        await using var host = EditorialHost.Create(
            new Dictionary<string, string?>(),
            services: collection => collection.AddSingleton<IStartupFilter, PeerAddress>());
        await using var limited = host.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("RateLimits:GlobalPolicy", "visitor")
            .UseSetting("RateLimits:Policies:visitor:PermitLimit", $"{Permitted}")
            .UseSetting("RateLimits:Policies:visitor:Window", "01:00:00"));
        using var client = EditorialSignIn.Anonymous(limited);
        var isMapped = network.StartsWith("::ffff", StringComparison.Ordinal);

        for (var sent = 0; sent < Permitted; sent++)
        {
            // The mapped address and its IPv4 form are one visitor; the /64 has a new address each time.
            var peer = isMapped ? (sent % 2 == 0 ? network : "203.0.113.") + "7" : $"{network}{sent + 1:x}";
            using var allowed = await SendAsync(client, peer);
            allowed.StatusCode.Should().Be(HttpStatusCode.OK, $"request {sent + 1} is within the limit");
        }

        using var refused = await SendAsync(client, isMapped ? "203.0.113.7" : $"{network}ffff");
        using var neighbour = await SendAsync(client, other);

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        neighbour.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string peer)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/robots.txt");
        request.Headers.Add(PeerHeader, peer);
        return await client.SendAsync(request);
    }

    /// <summary>Sets the socket peer from <see cref="PeerHeader"/> before the host's own pipeline runs.</summary>
    private sealed class PeerAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, pipeline) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[PeerHeader].ToString());
                return pipeline(context);
            });
            next(app);
        };
    }
}
