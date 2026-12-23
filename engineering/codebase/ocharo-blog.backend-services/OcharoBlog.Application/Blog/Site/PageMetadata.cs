using System.Net;
using System.Text.Json.Nodes;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents what search engines and link previews read about a page.</summary>
/// <param name="Title">The page's own title.</param>
/// <param name="Description">The page's description.</param>
/// <param name="SiteName">The app the page belongs to.</param>
/// <param name="Language">The language of the page's content.</param>
/// <param name="Url">The page's absolute address; none for a page kept out of search or a site without one.</param>
/// <param name="Type">The Open Graph type: <c>website</c>, <c>article</c> or <c>product</c>.</param>
/// <param name="ImageUrl">The absolute address of the image a preview shows; none when the page has none.</param>
/// <param name="ImageAlt">What the image shows.</param>
/// <param name="StructuredData">The schema.org object of the page; none for a list.</param>
internal sealed record PageMetadata(
    string Title,
    string Description,
    string SiteName,
    string Language,
    string? Url,
    string Type = "website",
    string? ImageUrl = null,
    string? ImageAlt = null,
    JsonObject? StructuredData = null)
{
    /// <summary>Renders the elements the page's head carries.</summary>
    public string Render()
    {
        var card = ImageUrl is null ? "summary" : "summary_large_image";
        return Property("og:title", Title)
            + Property("og:description", Description)
            + Property("og:type", Type)
            + Property("og:site_name", SiteName)
            + (Territory(Language) is { } locale ? Property("og:locale", locale) : "")
            + (Url is null ? "" : Property("og:url", Url))
            + (ImageUrl is null ? "" : Property("og:image", ImageUrl))
            + (ImageUrl is null || string.IsNullOrWhiteSpace(ImageAlt) ? "" : Property("og:image:alt", ImageAlt))
            + $"<meta name=\"twitter:card\" content=\"{card}\">"
            + (StructuredData is null || Url is null
                ? ""
                // The serializer escapes angle brackets, so no value can close the element.
                : $"<script type=\"application/ld+json\">{StructuredData.ToJsonString()}</script>");
    }

    /// <summary>Names a language as Open Graph does, with its territory; none for one it cannot tell.</summary>
    private static string? Territory(string language)
    {
        return language switch
        {
            "en" => "en_US",
            "uz" => "uz_UZ",
            "ru" => "ru_RU",
            _ => null,
        };
    }

    private static string Property(string name, string value)
    {
        return $"<meta property=\"{name}\" content=\"{WebUtility.HtmlEncode(value)}\">";
    }
}
