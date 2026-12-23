using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Models;

namespace OcharoMarketing.Infrastructure.Inquiries.Models;

/// <summary>Represents a catalogue listing with the time it was read.</summary>
/// <param name="Listing">The listing.</param>
/// <param name="ReadAt">When it was read.</param>
internal sealed record ReadCatalogueListingModel(CatalogueListingModel Listing, DateTimeOffset ReadAt);
