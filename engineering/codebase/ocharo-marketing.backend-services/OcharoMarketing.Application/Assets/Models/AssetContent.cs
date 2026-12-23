namespace OcharoMarketing.Application.Assets.Models;

/// <summary>Holds where an asset's bytes come from: a short-lived Files link, or the local blob's bytes.</summary>
/// <param name="Asset">The asset.</param>
/// <param name="Location">The Files link, valid for <see cref="LinkLifetime"/>; none for local bytes.</param>
/// <param name="Bytes">The checked local bytes; none for a Files link.</param>
public sealed record AssetContent(AssetModel Asset, Uri? Location, byte[]? Bytes)
{
    /// <summary>How long a Files link stays valid; a cached redirect must expire before it.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);
}
