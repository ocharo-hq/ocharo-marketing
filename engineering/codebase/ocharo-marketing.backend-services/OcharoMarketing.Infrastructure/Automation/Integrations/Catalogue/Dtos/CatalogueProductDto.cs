namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;

/// <summary>Represents a published product, as the catalogue's feed carries it.</summary>
internal sealed record CatalogueProductDto
{
    /// <summary>Gets the product's id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the product's revision in the catalogue.</summary>
    public required int Revision { get; init; }

    /// <summary>Gets the product's name in the feed's language.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the garment family's key.</summary>
    public string? GarmentType { get; init; }

    /// <summary>Gets the product's fabric in the feed's language.</summary>
    public string? Fabric { get; init; }

    /// <summary>Gets the product's description in the feed's language.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the sizes the product is made in.</summary>
    public required IReadOnlyList<string> Sizes { get; init; }

    /// <summary>Gets whether the product is in stock or made to order, such as <c>in-stock</c>.</summary>
    public string? Availability { get; init; }

    /// <summary>Gets the sizes a customer can order now.</summary>
    public IReadOnlyList<string>? AvailableSizes { get; init; }

    /// <summary>Gets the public prices; none while they are unconfirmed.</summary>
    public CataloguePricingDto? Pricing { get; init; }

    /// <summary>Gets the product's copy per language.</summary>
    public required CatalogueLocalesDto Locales { get; init; }

    /// <summary>Gets the product's images, in display order.</summary>
    public required IReadOnlyList<CatalogueImageDto> Images { get; init; }
}
