using System.Text.Json;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Models;

namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue;

/// <summary>Parses the catalogue's public JSON feed into its entries.</summary>
internal static class CatalogueFeedParser
{
    private const string EnvelopeProperty = "data";
    private const string ProductsProperty = "products";
    private const string ReleaseProperty = "release";
    private const string WithdrawnProperty = "isWithdrawn";
    private const string IdProperty = "id";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
    };

    /// <summary>Reads every entry on its own, so a malformed one leaves the others readable.</summary>
    /// <param name="json">The feed, bare or inside the SDK's <c>data</c> envelope.</param>
    /// <exception cref="JsonException">The text is no feed.</exception>
    public static CatalogueFeedModel Parse(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        var feed = document.RootElement;
        if (!TryGet(feed, ProductsProperty, out var products) && TryGet(feed, EnvelopeProperty, out var data))
        {
            feed = data;
            TryGet(feed, ProductsProperty, out products);
        }

        if (products.ValueKind != JsonValueKind.Array)
            throw new JsonException("The feed lists no products.");

        return new CatalogueFeedModel
        {
            Items = products.EnumerateArray().Select((entry, index) => ReadItem(entry, index + 1)).ToList(),
            IsWithdrawn = TryGet(feed, ReleaseProperty, out var release)
                && TryGet(release, WithdrawnProperty, out var isWithdrawn)
                && isWithdrawn.ValueKind == JsonValueKind.True,
        };
    }

    private static CatalogueFeedItemModel ReadItem(JsonElement entry, int place)
    {
        var id = ReadId(entry);
        return new CatalogueFeedItemModel
        {
            ProductId = id,
            Key = id ?? $"#{place}",
            Product = id is null ? null : ReadProduct(entry),
        };
    }

    /// <summary>Reads an entry's id; null for one no product can carry.</summary>
    private static string? ReadId(JsonElement entry)
    {
        try
        {
            return TryGet(entry, IdProperty, out var id)
                && id.ValueKind == JsonValueKind.String
                && id.GetString() is { } text
                && !string.IsNullOrWhiteSpace(text)
                && !text.Any(char.IsControl)
                    ? text
                    : null;
        }
        catch (InvalidOperationException)
        {
            // The id holds half a surrogate pair.
            return null;
        }
    }

    private static CatalogueProductDto? ReadProduct(JsonElement entry)
    {
        try
        {
            return entry.Deserialize<CatalogueProductDto>(Options);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value);
    }
}
