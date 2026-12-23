namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;

/// <summary>Represents a product's public prices, in UZS.</summary>
internal sealed record CataloguePricingDto
{
    /// <summary>Gets the price of one piece.</summary>
    public decimal? Retail { get; init; }

    /// <summary>Gets the price of one piece in a wholesale order.</summary>
    public decimal? Wholesale { get; init; }
}
