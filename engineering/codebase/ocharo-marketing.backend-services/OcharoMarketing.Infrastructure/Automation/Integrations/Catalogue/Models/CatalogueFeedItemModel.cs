using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;

namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Models;

/// <summary>Represents one entry of the catalogue's feed, readable or not.</summary>
internal sealed record CatalogueFeedItemModel
{
    /// <summary>Gets the id the entry names; null when it names none.</summary>
    public string? ProductId { get; init; }

    /// <summary>Gets the entry's name for people: its product id, else its place, such as <c>#3</c>.</summary>
    public required string Key { get; init; }

    /// <summary>Gets the product; null when the entry is malformed.</summary>
    public CatalogueProductDto? Product { get; init; }
}
