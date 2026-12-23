using OcharoBlog.Application.Blog.Enums;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents a rendered public resource.</summary>
/// <param name="Content">The resource's text; empty for a moved one.</param>
/// <param name="ContentType">The media type of the text.</param>
/// <param name="Status">How the resource answers its path.</param>
/// <param name="Location">The address that answers for a moved resource; none for any other.</param>
/// <param name="Version">The version a stylesheet's or script's address may name; none for a page.</param>
public sealed record SitePage(
    string Content,
    string ContentType,
    SitePageStatus Status = SitePageStatus.Found,
    string? Location = null,
    string? Version = null)
{
    /// <summary>Creates the answer for a path whose content has another address now.</summary>
    /// <param name="location">The current address.</param>
    public static SitePage Moved(string location)
    {
        return new SitePage("", "text/html; charset=utf-8", SitePageStatus.Moved, location);
    }
}
