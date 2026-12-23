namespace OcharoMarketing.Application.Assets.Models;

/// <summary>Represents what a rendered card shows.</summary>
public sealed record CardOriginModel
{
    /// <summary>Gets the card's asset.</summary>
    public required string AssetId { get; init; }

    /// <summary>Gets the title the card was rendered with; empty for one rendered without.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the name of the product it shows; none for a product Marketing no longer holds.</summary>
    public string? ProductName { get; init; }

    /// <summary>Gets the preset it was rendered with.</summary>
    public string? PresetId { get; init; }
}
