namespace OcharoMarketing.Application.Products.Models;

/// <summary>Represents a product and the facts posts may state.</summary>
public sealed record ProductModel(
    string Id,
    string Name,
    string Category,
    string Material,
    string Description,
    string HeroAssetId,
    string[] AssetIds,
    string[] Sizes,
    decimal? Price,
    string Currency,
    string ReviewStatus,
    string SourceRevision,
    string[] Issues,
    IReadOnlyDictionary<string, ProductCopyModel>? Copy = null, decimal? WholesalePrice = null,
    string? Availability = null, string[]? AvailableSizes = null, DateTimeOffset? WithdrawnAt = null);
