namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;

/// <summary>Represents a product's copy in one language, as the catalogue's feed carries it.</summary>
internal sealed record CatalogueCopyDto
{
    /// <summary>Gets how far the copy's review is; <c>approved</c> once done.</summary>
    public string? Status { get; init; }

    /// <summary>Gets the product's name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the product's fabric.</summary>
    public string? Fabric { get; init; }

    /// <summary>Gets the product's decoration.</summary>
    public string? Decoration { get; init; }

    /// <summary>Gets the product's description.</summary>
    public string? Description { get; init; }
}
