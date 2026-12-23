using OcharoBlog.Application.Blog.Enums;

namespace OcharoBlog.Application.Blog.Models;

/// <summary>Represents one read of the released catalogue, all of it from the same release.</summary>
/// <param name="Products">The released products.</param>
/// <param name="Edition">The release's fixed-page edition.</param>
/// <param name="AvailableLocales">The languages the release is published in.</param>
/// <param name="Catalogues">The release's named catalogues.</param>
/// <param name="Status">What the read learned about the release.</param>
public sealed record CatalogueSnapshot(
    IReadOnlyList<CatalogueProduct> Products,
    CatalogueEdition? Edition = null,
    IReadOnlyList<string>? AvailableLocales = null,
    IReadOnlyList<CatalogueCollection>? Catalogues = null,
    CatalogueReleaseStatus Status = CatalogueReleaseStatus.Available)
{
    /// <summary>Gets the read of a catalogue with no release.</summary>
    public static CatalogueSnapshot NotReleased { get; } = new([], Status: CatalogueReleaseStatus.NotReleased);

    /// <summary>Gets the read of a release that could not be read.</summary>
    public static CatalogueSnapshot Unavailable { get; } = new([], Status: CatalogueReleaseStatus.Unavailable);
}

/// <summary>Platform-owned, explicitly released presentation. Marketing does not author or mutate its pages.</summary>
public sealed record CatalogueEdition(string Id, string BrandId, string SourceDesignId, int SourceRevision,
    string Title, string Locale, string TemplateId, int PageCount, DateTimeOffset ReleasedAt,
    string PdfUrl, IReadOnlyList<CatalogueEditionPage> Pages);

public sealed record CatalogueEditionPage(string Id, int Number, string Title, decimal WidthMm, decimal HeightMm,
    IReadOnlyList<string> ProductIds, string ImageUrl, string PdfUrl, string PngUrl);

/// <summary>A named released catalogue may expose a responsive web version, a fixed PDF version, or both.</summary>
public sealed record CatalogueCollection(string Id, string Slug, string Title, string? Description, string Locale,
    DateTimeOffset UpdatedAt, IReadOnlyList<string> AvailableLocales, CatalogueWeb? Web, CatalogueEdition? Pdf);

public sealed record CatalogueWeb(string Theme, IReadOnlyList<CatalogueWebPage> Pages, string MediaGroup = "all",
    CataloguePriceDisplay? PriceDisplay = null, IReadOnlyDictionary<string, string>? Copy = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? ProductMedia = null);
public sealed record CataloguePriceDisplay(bool Show = true, bool ShowCurrency = true, bool ShowQuantity = true,
    bool ShowRetail = true, bool ShowWholesale = true);
public sealed record CatalogueWebPage(string Id, string Title, string Layout, IReadOnlyList<string> ProductIds);
