using Microsoft.AspNetCore.Mvc;
using OcharoBlog.Application.Blog.Enums;
using OcharoBlog.Application.Blog.Site;

namespace OcharoBlog.Api.Blog.Extensions;

/// <summary>Extends the public site's controllers with the HTTP answer of a rendered resource.</summary>
public static class SitePageExtensions
{
    /// <summary>Holds how long a client keeps a stylesheet or script whose address names its version.</summary>
    private const string VersionedAsset = "public, max-age=31536000, immutable";

    /// <summary>Holds the seconds a client waits before it asks for an unavailable page again.</summary>
    private const string RetryAfterSeconds = "60";

    /// <summary>Answers a page with its status, a moved one with its current address.</summary>
    /// <param name="controller">The controller handling the request.</param>
    /// <param name="page">The rendered resource.</param>
    /// <remarks>A page is stored but asked about on every use: its ETag answers an unchanged one with 304.</remarks>
    public static IActionResult Answer(this ControllerBase controller, SitePage page)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(page);

        if (page.Status == SitePageStatus.Moved)
        {
            // A story may take its old address back, and a kept 301 would then lead in a circle.
            controller.Response.Headers.CacheControl = "no-cache";
            return controller.RedirectPermanent(page.Location!);
        }

        var isVersioned = page.Version is { } version && controller.Request.Query["v"] == version;
        controller.Response.Headers.CacheControl = isVersioned ? VersionedAsset : "no-cache";
        if (page.Status == SitePageStatus.Unavailable) controller.Response.Headers.RetryAfter = RetryAfterSeconds;

        return new ContentResult
        {
            StatusCode = page.Status switch
            {
                SitePageStatus.NotFound => StatusCodes.Status404NotFound,
                SitePageStatus.Unavailable => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status200OK,
            },
            Content = page.Content,
            ContentType = page.ContentType,
        };
    }
}
