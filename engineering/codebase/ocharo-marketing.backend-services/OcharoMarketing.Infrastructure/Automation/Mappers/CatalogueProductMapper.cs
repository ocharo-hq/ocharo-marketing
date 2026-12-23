using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;

namespace OcharoMarketing.Infrastructure.Automation.Mappers;

/// <summary>Maps a product of the catalogue's feed to the product posts are made from.</summary>
internal static class CatalogueProductMapper
{
    private const string Currency = "UZS";
    private const string ApprovedCopy = "approved";
    private const string DraftCopy = "draft";

    /// <summary>Maps a feed product over the images stored for it.</summary>
    /// <param name="source">The feed's product.</param>
    /// <param name="assetIds">The stored images, the main one first.</param>
    public static ProductModel ToProduct(this CatalogueProductDto source, IReadOnlyList<string> assetIds)
    {
        var copy = ToCopy(source.Locales);
        var languages = Enum.GetValues<LocaleType>().Length;
        var approved = copy.Values.Count(x => x.Status == ApprovedCopy);
        var isApproved = approved == languages;

        return new ProductModel(
            source.Id,
            Text(source.Name) ?? source.Id,
            Text(source.GarmentType) ?? "",
            Text(source.Fabric) ?? "",
            Text(source.Description) ?? "",
            assetIds[0],
            [.. assetIds],
            [.. source.Sizes],
            source.Pricing?.Retail,
            Currency,
            isApproved ? "approved-copy" : "needs-review",
            $"catalogue:{source.Id}:r{source.Revision}",
            isApproved ? [] : [$"Copy approved in {approved} of {languages} languages in the catalogue."],
            copy,
            source.Pricing?.Wholesale,
            Text(source.Availability),
            source.AvailableSizes is null ? null : [.. source.AvailableSizes]);
    }

    private static Dictionary<string, ProductCopyModel> ToCopy(CatalogueLocalesDto locales)
    {
        var copy = new Dictionary<string, ProductCopyModel>();
        Add(LocaleType.Uz, locales.Uz);
        Add(LocaleType.Ru, locales.Ru);
        Add(LocaleType.En, locales.En);
        return copy;

        void Add(LocaleType locale, CatalogueCopyDto? source)
        {
            if (source is null) return;
            copy[locale.ToText()] = new ProductCopyModel(
                Text(source.Status) ?? DraftCopy,
                Text(source.Name),
                Text(source.Fabric),
                Text(source.Decoration),
                Text(source.Description));
        }
    }

    /// <summary>Returns a text; null for a blank one.</summary>
    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
