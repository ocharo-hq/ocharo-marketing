namespace OcharoMarketing.Application.Assets.Models;

/// <summary>Represents a small picture of an asset.</summary>
public sealed record AssetPreviewModel
{
    /// <summary>Gets the picture's bytes.</summary>
    public required byte[] Bytes { get; init; }

    /// <summary>Gets the media type of the bytes.</summary>
    public required string ContentType { get; init; }
}
