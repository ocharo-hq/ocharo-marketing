namespace OcharoMarketing.Application.RuntimeConfig.Models;

/// <summary>Holds the public addresses the SPA reads at startup; an unset one is left out.</summary>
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
