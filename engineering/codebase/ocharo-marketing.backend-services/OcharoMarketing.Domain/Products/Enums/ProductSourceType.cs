namespace OcharoMarketing.Domain.Products.Enums;

/// <summary>Refers to where Marketing got a product's facts.</summary>
public enum ProductSourceType
{
    /// <summary>Refers to the bundle Marketing ships and imports at first boot.</summary>
    Seed,

    /// <summary>Refers to Ocharo Catalogue's public feed.</summary>
    Catalogue,

    /// <summary>Refers to the Platform's published release feed.</summary>
    Platform,
}
