namespace OcharoMarketing.Persistence.Products.ReadProjections;

/// <summary>Represents a product's document with the fields a list filters by.</summary>
internal sealed record ProductReadProjection
{
    /// <summary>Gets the product's id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the product's document.</summary>
    public required string Json { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets when a feed stopped listing the product; none while it is listed.</summary>
    public DateTimeOffset? WithdrawnAt { get; init; }
}
