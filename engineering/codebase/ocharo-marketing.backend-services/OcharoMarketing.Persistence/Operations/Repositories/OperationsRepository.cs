using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Operations.Models;
using OcharoMarketing.Application.Operations.Repositories;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence.Operations.ReadProjections;

namespace OcharoMarketing.Persistence.Operations.Repositories;

/// <summary>Accesses compare-and-swap settings, append-only observations and the counts of posting.</summary>
public sealed class OperationsRepository(OcharoMarketingDbContext db) : IOperationsRepository
{
    public Task<string?> ReadAsync(string key, CancellationToken ct) =>
        db.Metadata.AsNoTracking().Where(x => x.Id == "operations:" + key).Select(x => x.Json).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken ct) =>
        await db.Metadata
            .AsNoTracking()
            .Where(x => x.Id.StartsWith("operations:" + prefix))
            .Select(x => x.Json)
            .ToArrayAsync(ct);

    public async Task<bool> CompareExchangeAsync(string key, string? expectedJson, string json, CancellationToken ct)
    {
        var id = "operations:" + key;
        if (expectedJson is not null)
            return await db.Metadata.Where(x => x.Id == id && x.Json == expectedJson)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.Json, json), ct) == 1;
        return await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO marketing.metadata (id, json) VALUES ({id}, CAST({json} AS jsonb))
             ON CONFLICT (id) DO NOTHING
             """,
            ct) == 1;
    }

    public async Task<IReadOnlyList<EngagementObservationModel>> GetLatestObservationsAsync(
        int limit,
        CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<string>(
            $"""
             SELECT json::text AS "Value"
             FROM marketing.metadata
             WHERE starts_with(id, 'operations:engagement:')
             ORDER BY
                 (json -> 'observation' ->> 'observedAt')::timestamptz DESC,
                 (json ->> 'recordedAt')::timestamptz DESC,
                 id
             LIMIT {limit}
             """).ToListAsync(ct);
        return rows.Select(MarketingJson.Read<EngagementObservationModel>).ToArray();
    }

    public async Task<PostingCountsModel> CountPostingAsync(
        DateTimeOffset now,
        DateTimeOffset weekStart,
        DateTimeOffset weekEnd,
        CancellationToken ct)
    {
        var approvedUnplanned = await db.Database.SqlQuery<int>(
            $"""
             SELECT count(*)::integer AS "Value"
             FROM marketing.drafts AS draft
             WHERE draft.approved_revision = draft.revision
                 AND draft.archived_at IS NULL
                 AND NOT EXISTS (
                     SELECT 1
                     FROM marketing.schedules AS plan
                     WHERE plan.draft_id = draft.id
                         AND plan.status <> 'cancelled')
             """).ToListAsync(ct);
        var observations = await db.Metadata
            .CountAsync(x => x.Id.StartsWith("operations:engagement:"), ct);
        var deliveries = await db.PublicationOperations
            .GroupBy(x => x.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return new PostingCountsModel
        {
            ApprovedUnplanned = approvedUnplanned.Single(),
            Queued = deliveries.GetValueOrDefault(PublicationStatus.Queued),
            Running = deliveries.GetValueOrDefault(PublicationStatus.Running),
            Failed = deliveries.GetValueOrDefault(PublicationStatus.Failed),
            Unknown = deliveries.GetValueOrDefault(PublicationStatus.Unknown),
            Held = deliveries.GetValueOrDefault(PublicationStatus.Held),
            Observations = observations,
            Channels = await CountChannelsAsync(now, weekStart, weekEnd, ct),
        };
    }

    public async Task<IReadOnlyList<PublicationOperationModel>> GetAttentionDeliveriesAsync(
        DateTimeOffset missedBefore,
        int limit,
        CancellationToken ct)
    {
        var instant = missedBefore.ToUniversalTime();
        var rows = await db.Database.SqlQuery<string>(
            $"""
             SELECT json::text AS "Value"
             FROM marketing.publication_operations
             WHERE status IN ('failed', 'unknown', 'held')
                 OR status = 'queued' AND due_at < {instant}
             ORDER BY (json ->> 'updatedAt')::timestamptz DESC, id
             LIMIT {limit}
             """).ToListAsync(ct);
        return rows.Select(MarketingJson.Read<PublicationOperationModel>).ToArray();
    }

    public async Task<IReadOnlyList<MetricCacheModel>> GetMetricsAsync(
        int maximumPlans,
        int maximumHistory,
        CancellationToken ct)
    {
        var plans = await db.Schedules.AsNoTracking()
            .Where(x => x.Status == ScheduleStatus.Published || x.Status == ScheduleStatus.Unknown)
            .OrderByDescending(x => x.ScheduledAt)
            .ThenBy(x => x.Id)
            .Take(maximumPlans)
            .Select(x => x.Id)
            .ToArrayAsync(ct);
        // A metric shows its last known value: a failed read after it never hides it.
        var latest = await db.Database.SqlQuery<MetricReadProjection>(
            $"""
             SELECT DISTINCT ON (schedule_id, name)
                 schedule_id,
                 json::text AS json,
                 1 AS total
             FROM marketing.metric_observations
             WHERE schedule_id = ANY({plans})
             ORDER BY schedule_id, name, (json ->> 'value') IS NULL, recorded_at DESC, id
             """).ToListAsync(ct);
        var history = maximumHistory == 0 ? [] : await db.Database.SqlQuery<MetricReadProjection>(
            $"""
             SELECT schedule_id, json, total
             FROM (
                 SELECT
                     schedule_id,
                     json::text AS json,
                     (count(*) OVER (PARTITION BY schedule_id))::integer AS total,
                     row_number() OVER (PARTITION BY schedule_id ORDER BY recorded_at DESC, id) AS place
                 FROM marketing.metric_observations
                 WHERE schedule_id = ANY({plans})) AS ranked
             WHERE place <= {maximumHistory}
             ORDER BY schedule_id, place
             """).ToListAsync(ct);
        var attempts = await db.Database.SqlQuery<MetricReadProjection>(
            $"""
             SELECT DISTINCT ON (schedule_id)
                 schedule_id,
                 json::text AS json,
                 1 AS total
             FROM marketing.metric_read_attempts
             WHERE schedule_id = ANY({plans})
                 AND purpose = 'metrics'
             ORDER BY schedule_id, attempted_at DESC, id
             """).ToListAsync(ct);
        var latestOf = latest.ToLookup(x => x.ScheduleId, StringComparer.Ordinal);
        var historyOf = history.ToLookup(x => x.ScheduleId, StringComparer.Ordinal);
        var attemptOf = attempts.ToDictionary(x => x.ScheduleId, StringComparer.Ordinal);
        return plans
            .Select(id => new MetricCacheModel(
                id,
                latestOf[id].Select(ReadObservation).ToArray(),
                attemptOf.TryGetValue(id, out var last) ? MarketingJson.Read<MetricAttemptModel>(last.Json) : null)
            {
                History = historyOf[id].Select(ReadObservation).ToArray(),
                HistoryTruncated = historyOf[id].Any(x => x.Total > maximumHistory),
            })
            .ToArray();
    }

    private static MetricObservationModel ReadObservation(MetricReadProjection row) =>
        MarketingJson.Read<MetricObservationModel>(row.Json);

    /// <summary>Counts each channel's plans, receipts and observations; a channel without any is left out.</summary>
    private async Task<IReadOnlyList<ChannelCountsModel>> CountChannelsAsync(
        DateTimeOffset now,
        DateTimeOffset weekStart,
        DateTimeOffset weekEnd,
        CancellationToken ct)
    {
        var instant = now.ToUnixTimeMilliseconds();
        var horizon = now.AddDays(7).ToUnixTimeMilliseconds();
        var plans = await db.Schedules
            .Where(x => x.Status == ScheduleStatus.Planned || x.Status == ScheduleStatus.Queued)
            .GroupBy(x => x.Channel)
            .Select(group => new
            {
                group.Key,
                Upcoming = group.Count(x => x.ScheduledAt >= instant && x.ScheduledAt < horizon),
                Due = group.Count(x => x.Status == ScheduleStatus.Planned && x.ScheduledAt < instant),
            })
            .ToDictionaryAsync(x => x.Key, ct);
        var observed = await ObserveChannelsAsync(weekStart.ToUniversalTime(), weekEnd.ToUniversalTime(), ct);
        return plans.Keys.Union(observed.Keys)
            .Select(channel => new ChannelCountsModel
            {
                Channel = channel,
                UpcomingPlans = plans.GetValueOrDefault(channel)?.Upcoming ?? 0,
                DuePlans = plans.GetValueOrDefault(channel)?.Due ?? 0,
                ConfirmedReceipts = observed.GetValueOrDefault(channel)?.ConfirmedReceipts ?? 0,
                ManualPosts = observed.GetValueOrDefault(channel)?.ManualPosts ?? 0,
                LastObservedAt = observed.GetValueOrDefault(channel)?.LastObservedAt,
            })
            .ToArray();
    }

    /// <summary>Reads each channel's receipts and observations; a post is its last observation, never two.</summary>
    private async Task<Dictionary<ChannelType, ChannelObservationReadProjection>> ObserveChannelsAsync(
        DateTimeOffset weekStart,
        DateTimeOffset weekEnd,
        CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<ChannelObservationReadProjection>(
            $"""
             WITH confirmed AS (
                 SELECT provider, schedule_id, (json ->> 'updatedAt')::timestamptz AS updated_at
                 FROM marketing.publication_operations
                 WHERE status = 'published'
                     AND json -> 'receipt' ->> 'stage' = 'published'
             ),
             recorded AS (
                 SELECT DISTINCT ON (json -> 'observation' ->> 'channel', json -> 'observation' ->> 'postUrl')
                     json -> 'observation' ->> 'channel' AS channel,
                     json -> 'observation' ->> 'scheduleId' AS schedule_id,
                     (json -> 'observation' ->> 'publishedAt')::timestamptz AS published_at,
                     (json -> 'observation' ->> 'observedAt')::timestamptz AS observed_at
                 FROM marketing.metadata
                 WHERE starts_with(id, 'operations:engagement:')
                 ORDER BY
                     json -> 'observation' ->> 'channel',
                     json -> 'observation' ->> 'postUrl',
                     (json -> 'observation' ->> 'observedAt')::timestamptz DESC,
                     (json ->> 'recordedAt')::timestamptz DESC
             ),
             facts AS (
                 SELECT
                     channel,
                     (published_at >= {weekStart} AND published_at < {weekEnd} AND NOT EXISTS (
                         SELECT 1
                         FROM confirmed
                         WHERE confirmed.provider = recorded.channel
                             AND confirmed.schedule_id = recorded.schedule_id))::integer AS manual,
                     0 AS receipt,
                     observed_at
                 FROM recorded
                 UNION ALL
                 SELECT provider, 0, (updated_at >= {weekStart} AND updated_at < {weekEnd})::integer, NULL
                 FROM confirmed
                 UNION ALL
                 SELECT json ->> 'provider', 0, 0, (json ->> 'observedAt')::timestamptz
                 FROM marketing.metric_observations
             )
             SELECT
                 channel,
                 sum(manual)::integer AS manual_posts,
                 sum(receipt)::integer AS confirmed_receipts,
                 max(observed_at) AS last_observed_at
             FROM facts
             GROUP BY channel
             """).ToListAsync(ct);
        var byChannel = new Dictionary<ChannelType, ChannelObservationReadProjection>();
        foreach (var row in rows)
            if (VocabularyExtensions.TryParse<ChannelType>(row.Channel, out var channel))
                byChannel[channel] = row;
        return byChannel;
    }
}
