using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using WoD.Sdk.Beta.Be.Identity.CurrentPrincipal;

namespace OcharoMarketing.Api.Access;

/// <summary>Recognizes the enquiry relay by its service token, ahead of the enquiry limit.</summary>
/// <remarks>A missing or refused token changes nothing: the enquiry counts by its address, never a 401.</remarks>
public sealed class InquiryRelayMiddleware(RequestDelegate next)
{
    /// <summary>Marks a request whose bearer token is the relay's, then runs the rest of the pipeline.</summary>
    /// <param name="http">The request.</param>
    public async Task InvokeAsync(HttpContext http)
    {
        var token = await http.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);
        if (token is { Succeeded: true, Principal: { } principal }
            && ClaimsPrincipalNormalizer.Normalize(principal) is
                { Kind: PrincipalKind.Service, ClientId: InquiryRelay.ClientId } caller
            && caller.Scopes.Contains(InquiryRelay.Scope))
            InquiryRelay.Admit(http);
        await next(http);
    }
}
