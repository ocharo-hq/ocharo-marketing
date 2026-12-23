using System.Diagnostics.CodeAnalysis;
using OcharoMarketing.Api.Core;

namespace OcharoMarketing.Api.Access;

/// <summary>How Marketing classifies a request, and the permissions its private routes check.</summary>
public static class MarketingAccess
{
    /// <summary>The permission every write to a private route needs.</summary>
    public const string EditPermission = "marketing:edit";

    /// <summary>The permission an approval write (<see cref="NeedsApproval"/>) needs, beside the edit one.</summary>
    public const string ApprovePermission = "marketing:approve";

    private const string SessionRoutes = "/api/identity";

    /// <summary>Whether a request never reads a session: a technical route or one under <c>/api/public/</c>.</summary>
    public static bool IsPublic(HttpRequest request) =>
        TechnicalRoutes.IsPublic(request) || Normalized(request).StartsWith("/api/public/", StringComparison.Ordinal);

    /// <summary>Whether a request needs a member's session: <c>/api</c> and <c>/preview</c>, in any case.</summary>
    public static bool IsPrivate(HttpRequest request)
    {
        if (IsPublic(request) || request.Path.StartsWithSegments(SessionRoutes)) return false;
        var path = Normalized(request);
        return path == "/api" || path.StartsWith("/api/", StringComparison.Ordinal)
            || path == "/preview" || path.StartsWith("/preview/", StringComparison.Ordinal);
    }

    /// <summary>Whether a private write route needs <see cref="ApprovePermission"/>: any not open to editors.</summary>
    /// <param name="endpoint">The matched route; none when the request matched nothing.</param>
    public static bool NeedsApproval(Endpoint? endpoint) =>
        IsRoute(endpoint)
        && endpoint.Metadata.GetMetadata<WritePermissionAttribute>()?.Permission != EditPermission;

    /// <summary>Whether a real route took the request: not the fallback, nor a 405 or 415 answer.</summary>
    private static bool IsRoute([NotNullWhen(true)] Endpoint? endpoint) =>
        endpoint is RouteEndpoint { Order: < int.MaxValue };

    /// <summary>Whether a request may change state: its method could and its route is no read route.</summary>
    /// <param name="method">The request's method.</param>
    /// <param name="endpoint">The matched route; none when the request matched nothing.</param>
    public static bool IsWrite(string method, Endpoint? endpoint) =>
        !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method)
        && endpoint?.Metadata.GetMetadata<ReadRouteAttribute>() is null;

    private static string Normalized(HttpRequest request) => (request.Path.Value ?? "/").ToLowerInvariant();
}
