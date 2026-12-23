using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using OcharoBlog.Api.Blog;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Infrastructure.Blog;
using WoD.Sdk.Beta.Be.Identity.Core.Organizations;
using WoD.Sdk.Beta.Be.Identity.CurrentPrincipal;

namespace OcharoBlog.Api.Access;

/// <summary>Admits a member of <c>Blog:OrganizationId</c> to the private routes their role covers.</summary>
/// <remarks>Runs after the BFF; the controllers read the admitted person from the <c>Ocharo.*</c> items.</remarks>
public sealed class EditorialAccessMiddleware(RequestDelegate next, IOptions<BlogOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var path = (context.Request.Path.Value ?? "/").ToLowerInvariant();
        if (TechnicalRoutes.IsPublic(context.Request)
            || EditorialAccess.IsSessionRoute(path)
            || !await IsPrivateAsync(context, path, options.Value.OrganizationId))
        {
            await next(context);
            return;
        }

        if (EditorialAccess.OffersExportToken(context.Request, path))
        {
            await AdmitExportTokenAsync(context);
            return;
        }

        var user = context.User;
        var subject = user.FindFirst(EditorialIdentity.SubjectClaim)?.Value;
        if (user.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(subject))
        {
            await ProblemAsync(context, StatusCodes.Status401Unauthorized, "Sign in to continue", "sign_in_required");
            return;
        }

        var organization = options.Value.OrganizationId;
        if (!EditorialIdentity.IsMember(user, organization))
        {
            await ProblemAsync(
                context,
                StatusCodes.Status403Forbidden,
                "This account is not a member of the Ocharo organization",
                "organization_access_required");
            return;
        }

        var writes = EditorialAccess.IsWrite(context.Request.Method);
        if (writes && !user.HasOrganizationPermission(organization, EditorialIdentity.EditPermission))
        {
            await ProblemAsync(
                context,
                StatusCodes.Status403Forbidden,
                "Editing access is required",
                "edit_permission_required");
            return;
        }

        var canApprove = user.HasOrganizationPermission(organization, EditorialIdentity.ApprovePermission);
        if (writes && !canApprove && EditorialAccess.IsApproval(path))
        {
            await ProblemAsync(
                context,
                StatusCodes.Status403Forbidden,
                "Publication approval access is required",
                "approval_permission_required");
            return;
        }

        context.Items["Ocharo.CanApprove"] = canApprove;
        context.Items["Ocharo.OrganizationId"] = organization.ToString("D");
        context.Items["Ocharo.UserId"] = subject;
        await next(context);
    }

    private async Task AdmitExportTokenAsync(HttpContext context)
    {
        var token = await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);
        if (!token.Succeeded)
        {
            await ProblemAsync(context, StatusCodes.Status401Unauthorized, "Sign in to continue", "sign_in_required");
            return;
        }

        // Only a service's own token counts here: a person reaches an export through the session's checks.
        var caller = ClaimsPrincipalNormalizer.Normalize(token.Principal!);
        if (caller.Kind != PrincipalKind.Service || !caller.Scopes.Contains(EditorialAccess.ExportScope))
        {
            await ProblemAsync(
                context,
                StatusCodes.Status403Forbidden,
                "This token may not read exports",
                "scope_required");
            return;
        }

        await next(context);
    }

    private static async Task<bool> IsPrivateAsync(HttpContext context, string path, Guid organization)
    {
        if (!EditorialAccess.IsMediaRoute(path)) return EditorialAccess.IsPrivateRoute(path);

        // An original keeps its metadata, such as where a photograph was taken, so only a web copy is ever public.
        if (EditorialAccess.PreviewedImage(path) is not { } sha) return true;

        // The session checks admit a member to every image, so asking who else may see it would be wasted.
        if (EditorialIdentity.IsMember(context.User, organization)) return true;

        var services = context.RequestServices;
        if (await services.GetRequiredService<IBlogRepository>().IsMediaPublicAsync(sha, context.RequestAborted))
            return false;

        // The published brand logo stands in for the settings' logo on every page, and Brand's own feed discloses it.
        var kit = await services.GetRequiredService<IBrandKit>().GetAsync(context.RequestAborted);
        return kit?.LogoSha256 != sha;
    }

    private static Task ProblemAsync(HttpContext context, int status, string title, string code) =>
        Results.Problem(
            statusCode: status,
            title: title,
            extensions: new Dictionary<string, object?> { ["code"] = code })
            .ExecuteAsync(context);
}
