using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using OcharoMarketing.Api.Access;

namespace OcharoMarketing.Api.Inquiries.RateLimits;

/// <summary>Limits public enquiries a minute: one budget per visitor's address, a wider one for the relay.</summary>
public sealed class InquiryRateLimitPolicy : IRateLimiterPolicy<string>
{
    /// <summary>The policy's name.</summary>
    public const string Name = "public-inquiries";

    /// <summary>The most enquiries a minute from one address.</summary>
    public const int AddressLimit = 8;

    /// <summary>The most enquiries a minute from the relay, which limits each visitor itself.</summary>
    public const int RelayLimit = 60;

    /// <inheritdoc />
    public Func<OnRejectedContext, CancellationToken, ValueTask>? OnRejected => null;

    /// <inheritdoc />
    public RateLimitPartition<string> GetPartition(HttpContext httpContext) => InquiryRelay.IsAdmitted(httpContext)
        ? PerMinute("relay:" + InquiryRelay.ClientId, RelayLimit)
        : PerMinute("address:" + Network(httpContext.Connection.RemoteIpAddress), AddressLimit);

    /// <summary>Names the network behind an address: an IPv6 one by its /64, which one connection holds.</summary>
    /// <param name="address">The visitor's address; none for a caller without one.</param>
    private static string Network(IPAddress? address)
    {
        if (address is null) return "none";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes(), 0, 8)
            : address.ToString();
    }

    private static RateLimitPartition<string> PerMinute(string partition, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });
}
