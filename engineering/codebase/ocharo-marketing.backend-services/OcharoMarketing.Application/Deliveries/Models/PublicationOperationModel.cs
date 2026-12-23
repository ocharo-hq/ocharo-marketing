using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Deliveries.Enums;

namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Represents one delivery of a plan: its status, its times and what the provider answered.</summary>
public sealed record PublicationOperationModel(
    string Id,
    string ScheduleId,
    string Provider,
    string ConnectionId,
    int ConnectionRevision,
    PublicationStatus Status,
    string Phase,
    DateTimeOffset DueAt,
    DateTimeOffset AuthorizedAt,
    DateTimeOffset? DispatchStartedAt,
    DateTimeOffset UpdatedAt,
    string? Message, ProviderReceipt? Receipt, PublicationSnapshotModel Snapshot)
{
    /// <summary>Gets when a delivery that could not be sent yet is tried again; none otherwise.</summary>
    public DateTimeOffset? NextAttemptAt { get; init; }

    /// <summary>Gets the plan's earlier operations, oldest first; none of them left a post.</summary>
    public PublicationAttemptModel[] PriorAttempts { get; init; } = [];

    /// <summary>Gets whether an operator can settle the delivery by their own word.</summary>
    public bool CanConfirm => Status == PublicationStatus.Unknown;

    /// <summary>Gets whether a new queue action can replace this operation.</summary>
    public bool CanQueueAgain => Status == PublicationStatus.Held;

    public bool CanCancel => Status is PublicationStatus.Queued or PublicationStatus.Held
        || Status == PublicationStatus.Running && DispatchStartedAt is null;
    public bool CanReconcile => Status == PublicationStatus.Unknown && Provider == "x" && Receipt is { Provider: "x" }
        && (
            Receipt.Stage == "published"
                || Receipt.Stage == "publication_unknown"
                    && Receipt.RelatedIds?.GetValueOrDefault("post_id") == Receipt.ExternalId);
    public string ReconciliationMessage =>
        CanReconcile
            ? "An explicit read-only X receipt check is available; provider credits and the configured read "
                + "budget apply."
            : Status == PublicationStatus.Unknown
        ? "Check the provider's account history, then confirm whether the post went out. This operation never "
            + "reposts by itself."
        : "Receipt details are available without contacting the provider.";
}
