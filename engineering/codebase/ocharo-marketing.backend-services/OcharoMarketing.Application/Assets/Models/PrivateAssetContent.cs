namespace OcharoMarketing.Application.Assets.Models;

/// <summary>Holds an asset with its checked bytes.</summary>
public sealed record PrivateAssetContent(AssetModel Asset, byte[] Bytes);
