using OcharoMarketing.Domain.Products.Enums;

namespace OcharoMarketing.Domain.Products.Entities;

/// <summary>Stores a product and its facts.</summary>
public sealed class ProductRecord
{
    /// <summary>Gets or sets the product's id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the product as the desk reads it.</summary>
    public string Json { get; set; } = string.Empty;

    /// <summary>Gets or sets where the product's facts came from.</summary>
    public ProductSourceType Source { get; set; }

    /// <summary>Gets or sets when a feed stopped listing the product; null while it is listed.</summary>
    public DateTimeOffset? WithdrawnAt { get; set; }
}
