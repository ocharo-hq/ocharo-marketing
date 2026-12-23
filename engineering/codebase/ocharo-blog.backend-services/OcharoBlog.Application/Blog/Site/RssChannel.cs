using System.Globalization;
using System.Xml.Linq;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents one app's news feed.</summary>
/// <param name="Title">The channel's title.</param>
/// <param name="Description">What the channel carries.</param>
/// <param name="Language">The language of its stories.</param>
/// <param name="Origin">The site's own address, without a trailing slash; none while the site has none.</param>
/// <param name="HomePath">The app's home.</param>
/// <param name="FeedPath">The feed's own path.</param>
/// <param name="Items">The stories, newest first.</param>
internal sealed record RssChannel(
    string Title,
    string Description,
    string Language,
    string? Origin,
    string HomePath,
    string FeedPath,
    IEnumerable<RssItem> Items)
{
    /// <summary>Holds the most stories a feed carries.</summary>
    private const int MaxItems = 50;

    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";

    /// <summary>Renders the RSS 2.0 text, the same until a story changes, so a reader's copy stays valid.</summary>
    public string Render()
    {
        var items = Items.Take(MaxItems).ToList();
        var channel = new XElement(
            "channel",
            new XElement("title", Title),
            new XElement("link", Origin + HomePath),
            new XElement("description", Description),
            new XElement("language", Language),
            items.Max(item => item.UpdatedAt) is { } changedAt
                ? new XElement("lastBuildDate", Rfc1123(changedAt))
                : null,
            new XElement(
                Atom + "link",
                new XAttribute("href", Origin + FeedPath),
                new XAttribute("rel", "self"),
                new XAttribute("type", "application/rss+xml")),
            items.Select(ToElement));
        var rss = new XElement(
            "rss",
            new XAttribute("version", "2.0"),
            new XAttribute(XNamespace.Xmlns + "atom", Atom),
            channel);
        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + rss.ToString(SaveOptions.DisableFormatting);
    }

    private XElement ToElement(RssItem item)
    {
        return new XElement(
            "item",
            new XElement("title", item.Title),
            new XElement("link", Origin + item.Path),
            new XElement("guid", new XAttribute("isPermaLink", Origin is null ? "false" : "true"), Origin + item.Path),
            new XElement("description", item.Description ?? ""),
            item.Category is null ? null : new XElement("category", item.Category),
            item.PublishedAt is { } at ? new XElement("pubDate", Rfc1123(at)) : null);
    }

    private static string Rfc1123(DateTimeOffset at)
    {
        return at.ToString("R", CultureInfo.InvariantCulture);
    }
}
