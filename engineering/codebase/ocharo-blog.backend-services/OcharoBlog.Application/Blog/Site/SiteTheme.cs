namespace OcharoBlog.Application.Blog.Site;

/// <summary>Holds the stylesheets and the script public pages load.</summary>
internal static class SiteTheme
{
    private const string Css = "text/css; charset=utf-8";

    /// <summary>Gets the first paint of every public page.</summary>
    public static SiteAsset BootSplash { get; } = new(PublicDocumentPaint.Css, Css);

    /// <summary>Gets the blog's stylesheet: the approved journal theme with the platform's additions.</summary>
    public static SiteAsset Blog { get; } = SiteAsset.Read("OcharoBlog.Site.css", Css);

    /// <summary>Gets the stylesheet of Atlas, Wear and the Catalogue.</summary>
    public static SiteAsset Apps { get; } = SiteAsset.Read("OcharoPublications.Site.css", Css);

    /// <summary>Gets the script of Atlas, Wear and the Catalogue.</summary>
    public static SiteAsset AppsScript { get; } =
        SiteAsset.Read("OcharoPublications.Site.js", "text/javascript; charset=utf-8");
}
