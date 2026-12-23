namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;

/// <summary>Represents a product's copy in the languages Marketing writes in.</summary>
internal sealed record CatalogueLocalesDto
{
    /// <summary>Gets the Uzbek copy.</summary>
    public CatalogueCopyDto? Uz { get; init; }

    /// <summary>Gets the Russian copy.</summary>
    public CatalogueCopyDto? Ru { get; init; }

    /// <summary>Gets the English copy.</summary>
    public CatalogueCopyDto? En { get; init; }
}
