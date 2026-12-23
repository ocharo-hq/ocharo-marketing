namespace OcharoMarketing.Application.Cards.Models;

/// <summary>Represents an image a card was queued with.</summary>
/// <param name="AssetId">The stored asset.</param>
/// <param name="Sha256">The hash its bytes had when the card was queued.</param>
public sealed record CardSourceImageModel(string AssetId, string Sha256);
