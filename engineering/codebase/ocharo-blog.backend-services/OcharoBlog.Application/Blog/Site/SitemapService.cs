using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Renders the live site's one sitemap: the blog, Atlas, Wear and the Catalogue.</summary>
public sealed class SitemapService(SiteSettingsService settings, SiteService blog, PublicationSiteService apps)
{
    /// <summary>Renders the sitemap.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The sitemap; none until the site has an address, since a sitemap holds absolute ones only.</returns>
    public async Task<SitePage?> RenderAsync(CancellationToken ct)
    {
        if ((await settings.GetAsync(ct)).Settings.BaseUrl is not { } origin) return null;

        var journal = await blog.GetSitemapAsync(ct);
        var others = await apps.GetSitemapAsync(ct);
        return new SitePage(
            SitemapDocument.Render(origin, journal.Concat(others)),
            "application/xml; charset=utf-8");
    }
}
