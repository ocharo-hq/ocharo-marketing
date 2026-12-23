using OcharoMarketing.Api.Access;
using OcharoMarketing.Infrastructure.Import;

namespace OcharoMarketing.Api.Import;

/// <summary>Answers the data routes 503 <c>import_pending</c> while an earlier SQLite store waits.</summary>
/// <remarks>Health, status, runtime config, session routes and the SPA stay open, so a deploy's checks pass.</remarks>
public sealed class ImportPendingMiddleware(RequestDelegate next, SqliteImportGate gate)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (IsDataRoute(context.Request) && gate.IsPending)
        {
            context.Response.Headers.RetryAfter = "60";
            await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Import pending",
                detail: "Marketing's earlier records are waiting for their import. Retry once it has run.",
                extensions: new Dictionary<string, object?> { ["code"] = "import_pending" }).ExecuteAsync(context);
            return;
        }
        await next(context);
    }

    /// <summary>Whether a request reads or writes records: a private route or one under <c>/api/public/</c>.</summary>
    private static bool IsDataRoute(HttpRequest request) =>
        MarketingAccess.IsPrivate(request)
        || (request.Path.Value ?? "/").StartsWith("/api/public/", StringComparison.OrdinalIgnoreCase);
}
