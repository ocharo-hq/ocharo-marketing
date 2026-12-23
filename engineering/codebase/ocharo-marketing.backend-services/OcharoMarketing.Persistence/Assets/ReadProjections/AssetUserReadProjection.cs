namespace OcharoMarketing.Persistence.Assets.ReadProjections;

/// <summary>Represents one record that uses an asset.</summary>
internal sealed record AssetUserReadProjection
{
    /// <summary>Gets what the record is, such as <c>product</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the name a person knows the record by.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a value indicating whether the record is over, so it needs the asset's bytes alone.</summary>
    public required bool IsPast { get; init; }
}
