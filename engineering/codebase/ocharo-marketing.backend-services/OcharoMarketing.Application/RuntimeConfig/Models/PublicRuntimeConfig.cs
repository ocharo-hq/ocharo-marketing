namespace OcharoMarketing.Application.RuntimeConfig.Models;

/// <summary>The runtime-config document the Marketing SPA reads: each Ocharo app address under the key the SPA
/// declares, left out when unset. The keys are the SPA's own names, so they keep their casing on the wire.</summary>
public sealed record PublicRuntimeConfig
{

    public string? DeskUrl { get; init; }

    public string? CatalogueUrl { get; init; }

    public string? StudioUrl { get; init; }

    public string? MarketingUrl { get; init; }

    public string? EditorialUrl { get; init; }

    public string? BrandUrl { get; init; }

    public string? EventsUrl { get; init; }

    public string? AtlasUrl { get; init; }

    public string? WearUrl { get; init; }

    public string? BlogUrl { get; init; }
}
