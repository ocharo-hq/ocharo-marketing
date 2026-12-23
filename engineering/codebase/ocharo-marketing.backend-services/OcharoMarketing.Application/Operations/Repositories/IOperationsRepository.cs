using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Operations.Models;

namespace OcharoMarketing.Application.Operations.Repositories;

/// <summary>Accesses compare-and-swap settings, append-only observations and the counts of posting.</summary>
public interface IOperationsRepository
{
    Task<string?> ReadAsync(string key, CancellationToken ct);
    Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken ct);
    Task<bool> CompareExchangeAsync(string key, string? expectedJson, string json, CancellationToken ct);

    /// <summary>Lists the engagement observations people recorded, last observed first.</summary>
    Task<IReadOnlyList<EngagementObservationModel>> GetLatestObservationsAsync(int limit, CancellationToken ct);

    /// <summary>Counts drafts, plans, deliveries and observations, whole and by channel.</summary>
    /// <param name="now">The instant that tells a coming plan from a missed one.</param>
    /// <param name="weekStart">The first instant of the week.</param>
    /// <param name="weekEnd">The instant the week ends before.</param>
    /// <param name="ct">Token to cancel the read.</param>
    Task<PostingCountsModel> CountPostingAsync(
        DateTimeOffset now,
        DateTimeOffset weekStart,
        DateTimeOffset weekEnd,
        CancellationToken ct);

    /// <summary>Lists the deliveries that failed, stand still or missed their time, last updated first.</summary>
    /// <param name="missedBefore">The instant before which a waiting delivery is late.</param>
    /// <param name="limit">The most deliveries.</param>
    /// <param name="ct">Token to cancel the read.</param>
    Task<IReadOnlyList<PublicationOperationModel>> GetAttentionDeliveriesAsync(
        DateTimeOffset missedBefore,
        int limit,
        CancellationToken ct);

    /// <summary>Lists the saved metrics of the latest plans that went out, latest first.</summary>
    /// <param name="maximumPlans">The most plans.</param>
    /// <param name="maximumHistory">The most past snapshots of each plan.</param>
    /// <param name="ct">Token to cancel the read.</param>
    Task<IReadOnlyList<MetricCacheModel>> GetMetricsAsync(int maximumPlans, int maximumHistory, CancellationToken ct);
}
