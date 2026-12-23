using System.Globalization;
using System.Xml.Linq;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Renders sitemaps.</summary>
internal static class SitemapDocument
{
    private static readonly XNamespace Schema = "http://www.sitemaps.org/schemas/sitemap/0.9";

    /// <summary>Renders the sitemap of the pages given, each once.</summary>
    /// <param name="origin">The site's own address, without a trailing slash.</param>
    /// <param name="entries">The pages.</param>
    /// <returns>The XML text.</returns>
    public static string Render(string origin, IEnumerable<SitemapEntry> entries)
    {
        var urls = entries.DistinctBy(entry => entry.Path).Select(entry => new XElement(
            Schema + "url",
            new XElement(Schema + "loc", origin + entry.Path),
            entry.UpdatedAt is { } at ? new XElement(Schema + "lastmod", Instant(at)) : null));
        var root = new XElement(Schema + "urlset", urls);
        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + root.ToString(SaveOptions.DisableFormatting);
    }

    private static string Instant(DateTimeOffset at)
    {
        return at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    }
}
