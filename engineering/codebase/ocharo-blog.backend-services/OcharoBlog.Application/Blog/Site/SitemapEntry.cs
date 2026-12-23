namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents one page a sitemap lists.</summary>
/// <param name="Path">The page's address from the site's root.</param>
/// <param name="UpdatedAt">When the page's content last changed; none when nothing records it.</param>
internal sealed record SitemapEntry(string Path, DateTimeOffset? UpdatedAt = null);
