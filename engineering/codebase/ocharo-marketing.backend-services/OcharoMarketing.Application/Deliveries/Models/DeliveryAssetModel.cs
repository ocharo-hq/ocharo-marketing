namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Names an image a delivery sends, by its id and hash.</summary>
public sealed record DeliveryAssetModel(string AssetId, string Sha256, string ContentType, string FileName);
