using System.Globalization;
using System.Text.Json.Nodes;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Creates the schema.org objects public pages describe themselves with.</summary>
internal static class StructuredData
{
    private const string Context = "https://schema.org";
    private const string Publisher = "Ocharo";

    /// <summary>Creates the object of a story's page.</summary>
    /// <param name="story">The story.</param>
    /// <param name="url">The page's absolute address.</param>
    /// <param name="imageUrl">The absolute address of the story's cover; none without one.</param>
    /// <param name="updatedAt">When the story was last saved; none when it is not known.</param>
    public static JsonObject Article(ArticleDocument story, string url, string? imageUrl, DateTimeOffset? updatedAt)
    {
        return Create("Article",
        [
            ("headline", story.Title),
            ("description", story.SeoDescription ?? story.Excerpt),
            ("inLanguage", story.Language),
            ("mainEntityOfPage", url),
            ("image", imageUrl),
            ("datePublished", Instant(story.PublishedAt)),
            ("dateModified", Instant(updatedAt)),
            ("author", Create("Organization", [("name", Publisher)], isRoot: false)),
            ("publisher", Create("Organization", [("name", Publisher)], isRoot: false)),
        ]);
    }

    /// <summary>Creates the object of a piece's page.</summary>
    /// <param name="product">The piece.</param>
    /// <param name="url">The page's absolute address.</param>
    /// <param name="imageUrls">The absolute addresses of the piece's photographs.</param>
    public static JsonObject Product(CatalogueProduct product, string url, IEnumerable<string> imageUrls)
    {
        var images = new JsonArray(imageUrls.Select(image => (JsonNode)image).ToArray());
        return Create("Product",
        [
            ("name", product.Name),
            ("description", product.Description),
            ("sku", product.Id),
            ("url", url),
            ("material", product.Fabric),
            ("image", images.Count == 0 ? null : images),
            ("brand", Create("Brand", [("name", Publisher)], isRoot: false)),
            ("offers", Offer(product, url)),
        ]);
    }

    private static JsonObject? Offer(CatalogueProduct product, string url)
    {
        var (price, currency) = product is { PriceAmount: { } amount, Currency: { } own }
            ? ((decimal?)amount, own)
            : (product.RetailPrice, "UZS");
        if (price is not { } known) return null;

        return Create(
            "Offer",
            [("price", known.ToString(CultureInfo.InvariantCulture)), ("priceCurrency", currency), ("url", url)],
            isRoot: false);
    }

    private static JsonObject Create(string type, (string Name, JsonNode? Value)[] members, bool isRoot = true)
    {
        var created = new JsonObject();
        if (isRoot) created["@context"] = Context;
        created["@type"] = type;
        foreach (var (name, value) in members)
        {
            if (value is not null) created[name] = value;
        }

        return created;
    }

    private static string? Instant(DateTimeOffset? at)
    {
        return at?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    }
}
