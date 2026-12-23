using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Generations.Models;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Api.Access;

/// <summary>Reads who is calling, as <see cref="MarketingAccessMiddleware"/> published it.</summary>
public static class MarketingCaller
{
    /// <summary>The signed-in person's subject; none for an anonymous request.</summary>
    /// <param name="http">The request.</param>
    public static string? UserId(HttpContext http)
    {
        return http.Items["Ocharo.UserId"] as string;
    }

    /// <summary>The bound organization the person was admitted to; none for an anonymous request.</summary>
    /// <param name="http">The request.</param>
    public static string? OrganizationId(HttpContext http)
    {
        return http.Items["Ocharo.OrganizationId"] as string;
    }

    /// <summary>The signed-in person the access middleware admitted, recorded on the job they ask for.</summary>
    /// <param name="http">The request.</param>
    public static JobRequester? Requester(HttpContext http)
    {
        return http.Items["Ocharo.UserId"] is string subject
            && http.Items["Ocharo.OrganizationId"] is string organization
            ? new(subject, organization)
            : null;
    }

    /// <summary>Names a write by the id its client made and the caller's organization; refuses one without.</summary>
    /// <param name="http">The request.</param>
    /// <param name="id">The id in the request.</param>
    public static WriteOperationModel Operation(HttpContext http, Guid? id)
    {
        if (id is not { } operationId || operationId == Guid.Empty)
            throw new AppException(MarketingErrors.Invalid("Provide a new UUID as operationId for this request."));
        return Guid.TryParse(OrganizationId(http), out var organization)
            ? new(operationId, organization)
            : throw new AppException(MarketingErrors.Unauthenticated("Sign in again to save this."));
    }
}
