namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Models;

/// <summary>Represents one language's feed: the entries of the catalogue's approved release.</summary>
internal sealed record CatalogueFeedModel
{
    /// <summary>Gets the entries, readable or not.</summary>
    public required IReadOnlyList<CatalogueFeedItemModel> Items { get; init; }

    /// <summary>Gets whether the catalogue withdrew the release; an earlier catalogue never says so.</summary>
    public bool IsWithdrawn { get; init; }
}
