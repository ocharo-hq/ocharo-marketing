using OcharoMarketing.Application.Posts.Models;

namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Holds what a delivery sends: the draft, the destination and the images, as queued.</summary>
public sealed record PublicationSnapshotModel(
    DraftModel Draft,
    DeliveryIdentityModel Identity,
    DeliveryAssetModel[] Media);
