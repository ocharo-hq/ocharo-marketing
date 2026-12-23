namespace OcharoMarketing.Persistence.Assets.ReadProjections;

/// <summary>Represents an asset's document with the fields a list filters and orders by.</summary>
internal sealed record AssetReadProjection
{
    /// <summary>Gets the asset's id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the asset's document.</summary>
    public required string Json { get; init; }

    /// <summary>Gets the file name.</summary>
    public required string FileName { get; init; }

    /// <summary>Gets the source note.</summary>
    public required string Provenance { get; init; }

    /// <summary>Gets the role.</summary>
    public required string Role { get; init; }

    /// <summary>Gets when the asset was archived; none for one in use.</summary>
    public required DateTimeOffset? ArchivedAt { get; init; }

    /// <summary>Gets when the asset was stored; the earliest instant when that was never recorded.</summary>
    public required DateTimeOffset CreatedAt { get; init; }
}
