using System.Net;
using System.Net.Sockets;

namespace OcharoBlog.Api.Access;

/// <summary>Names a visitor by network before a limit counts them: the /64 of an IPv6 address, else the IPv4.</summary>
/// <remarks>Runs after forwarded headers and before the rate limiter.</remarks>
public sealed class VisitorNetworkMiddleware(RequestDelegate next)
{
    /// <summary>The bytes of an IPv6 address that name its /64.</summary>
    private const int NetworkByteCount = 8;

    /// <summary>Replaces the connection's address with its network.</summary>
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Connection.RemoteIpAddress is { AddressFamily: AddressFamily.InterNetworkV6 } address)
            context.Connection.RemoteIpAddress = Network(address);
        return next(context);
    }

    private static IPAddress Network(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) return address.MapToIPv4();
        var bytes = address.GetAddressBytes();
        bytes.AsSpan(NetworkByteCount).Clear();
        return new IPAddress(bytes);
    }
}
