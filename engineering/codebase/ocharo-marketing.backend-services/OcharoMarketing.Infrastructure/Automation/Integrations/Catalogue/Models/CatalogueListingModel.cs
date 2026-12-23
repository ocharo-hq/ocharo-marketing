namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Models;

/// <summary>Represents which products the catalogue publishes, whatever the language.</summary>
internal sealed record CatalogueListingModel
{
    /// <summary>Gets the ids of the listed products.</summary>
    public required IReadOnlySet<string> ProductIds { get; init; }

    /// <summary>Gets why a product may be missing although it is published; null when the listing is whole.</summary>
    public string? Gap { get; init; }

    /// <summary>Gets whether a product the listing lacks is certainly not published.</summary>
    public bool IsComplete => Gap is null;
}
