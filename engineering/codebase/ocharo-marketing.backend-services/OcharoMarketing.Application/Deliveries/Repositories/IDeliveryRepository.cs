using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Deliveries.Entities;
using OcharoMarketing.Domain.Deliveries.Enums;

namespace OcharoMarketing.Application.Deliveries.Repositories;

/// <summary>Provides atomic durable publication authorization, ownership and observations.</summary>
public interface IDeliveryRepository
{
    Task<DeliveryConnectionRecord?> FindConnectionAsync(string id, CancellationToken ct);

    /// <summary>Revokes a connection's verification, holds its queued posts and returns how many it held.</summary>
    Task<int> RevokeConnectionAsync(string id, string message, DateTimeOffset now, CancellationToken ct);

    /// <summary>Saves a verification; a changed identity moves the revision and holds queued posts.</summary>
    Task<VerifiedConnectionModel> SaveVerifiedConnectionAsync(
        DeliveryIdentityModel identity,
        string configurationStamp,
        DateTimeOffset now,
        CancellationToken ct);
    Task<ScheduleModel?> FindScheduleAsync(string id, CancellationToken ct);
    Task<PublicationOperationModel?> FindOperationAsync(string scheduleId, CancellationToken ct);
    Task<PublicationOperationModel> QueueAsync(
        PublicationOperationModel operation,
        string configurationStamp,
        CancellationToken ct);
    Task RecoverExpiredAsync(DateTimeOffset now, CancellationToken ct);
    Task<PublicationClaim?> ClaimDueAsync(DateTimeOffset now, TimeSpan lease, CancellationToken ct);
    Task<bool> ConnectionMatchesAsync(PublicationClaim claim, string configurationStamp, CancellationToken ct);
    Task MarkDispatchAsync(PublicationClaim claim, DateTimeOffset now, CancellationToken ct);
    Task CheckpointAsync(PublicationClaim claim, ProviderReceipt receipt, DateTimeOffset now, CancellationToken ct);
    Task FinishAsync(
        PublicationClaim claim,
        PublicationStatus status,
        string message,
        ProviderReceipt? receipt,
        DateTimeOffset now,
        CancellationToken ct);

    /// <summary>Returns an operation that sent nothing to the queue, for its next attempt.</summary>
    /// <param name="claim">The worker's hold.</param>
    /// <param name="nextAttemptAt">When to try again; none tries as soon as a worker runs.</param>
    /// <param name="message">Why it waits.</param>
    /// <param name="resume">The finished upload the next attempt starts from.</param>
    /// <param name="now">The time of the write.</param>
    /// <param name="ct">Stops the write.</param>
    Task ReleaseAsync(
        PublicationClaim claim,
        DateTimeOffset? nextAttemptAt,
        string message,
        ProviderReceipt? resume,
        DateTimeOffset now,
        CancellationToken ct);
    Task HoldQueuedAsync(string? provider, string message, DateTimeOffset now, CancellationToken ct);

    /// <summary>Cancels a plan, and its delivery while nothing was sent; a repeat answers the cancelled plan.</summary>
    /// <param name="scheduleId">The plan.</param>
    /// <param name="expectedAt">The time the caller saw; a plan that stands elsewhere is refused.</param>
    /// <param name="now">The current time.</param>
    /// <param name="ct">Cancels the write.</param>
    Task<ScheduleModel> CancelAsync(
        string scheduleId,
        DateTimeOffset expectedAt,
        DateTimeOffset now,
        CancellationToken ct);

    Task<PublicationOperationModel> ApplyReconciliationAsync(
        string scheduleId,
        string expectedReceiptId,
        string connectionId,
        int connectionRevision,
        string configurationStamp,
        ProviderReceipt? verifiedReceipt,
        string message,
        DateTimeOffset now,
        CancellationToken ct);

    /// <summary>Settles an unknown operation by an operator's receipt: published when sent, else held.</summary>
    Task<PublicationOperationModel> ConfirmAsync(
        string scheduleId,
        string operationId,
        ProviderReceipt receipt,
        string message,
        DateTimeOffset now,
        CancellationToken ct);
    Task<MetricCacheModel> GetMetricsAsync(string scheduleId, CancellationToken ct);
    Task<string> ReserveMetricReadAsync(
        string scheduleId,
        string connectionId,
        int connectionRevision,
        DateTimeOffset now,
        int maximumPerHour,
        int cooldownSeconds,
        CancellationToken ct,
        MetricReadType purpose = MetricReadType.Metrics);
    Task CompleteMetricReadAsync(
        string attemptId,
        MetricAttemptModel attempt,
        IReadOnlyList<MetricObservationModel> observations,
        CancellationToken ct);
}
