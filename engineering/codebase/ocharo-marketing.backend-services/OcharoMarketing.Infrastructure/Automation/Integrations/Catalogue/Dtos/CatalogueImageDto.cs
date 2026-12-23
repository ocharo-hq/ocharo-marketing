namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;

/// <summary>Represents one image of a product, as the catalogue's feed carries it.</summary>
internal sealed record CatalogueImageDto
{
    /// <summary>Gets what the image shows, such as <c>cutout</c>.</summary>
    public string? Role { get; init; }

    /// <summary>Gets the image's address on the catalogue.</summary>
    public string? Url { get; init; }

    /// <summary>Gets the SHA-256 of the image's bytes, in hex.</summary>
    public string? Sha256 { get; init; }
}
