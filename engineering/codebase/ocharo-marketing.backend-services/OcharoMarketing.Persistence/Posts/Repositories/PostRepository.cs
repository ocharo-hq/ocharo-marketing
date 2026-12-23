using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Domain.Core;
using OcharoMarketing.Domain.Core.Entities;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Deliveries.Entities;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Entities;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence.Core.Extensions;
using OcharoMarketing.Persistence.Posts.ReadProjections;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Uniqueness;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Uniqueness.Extensions;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Persistence.Posts.Repositories;

/// <summary>Accesses drafts, their revisions and the plans made from them.</summary>
/// <remarks>Locks a plan's row before its delivery's, and a draft's assets before the draft.</remarks>
public sealed class PostRepository(OcharoMarketingDbContext db) : IPostRepository
{
    /// <summary>The unique index over a draft revision's live plans for one channel and time.</summary>
    private const string LiveSlotIndex = "ux_schedules_live_slot";

    public async Task<IReadOnlyList<DraftModel>> GetDraftsAsync(CancellationToken ct)
    {
        var rows = await DraftRows()
            .Where(x => x.ArchivedAt == null)
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Json)
            .ToListAsync(ct);
        return rows.Select(MarketingJson.Read<DraftModel>).ToArray();
    }

    public async Task<IReadOnlyList<DraftModel>> GetLatestDraftsAsync(
        int limit,
        IReadOnlyCollection<string> draftIds,
        CancellationToken ct)
    {
        var named = draftIds.ToArray();
        var latest = DraftRows()
            .Where(x => x.ArchivedAt == null)
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.Id)
            .Take(limit)
            .Select(x => x.Id);
        var rows = await DraftRows()
            .Where(x => x.ArchivedAt == null && (latest.Contains(x.Id) || named.Contains(x.Id)))
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Json)
            .ToListAsync(ct);
        return rows.Select(MarketingJson.Read<DraftModel>).ToArray();
    }

    public async Task<IReadOnlyDictionary<string, string>> GetTitlesAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken ct) =>
        await DraftRows().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Title ?? "", ct);

    public Task<PageDto<DraftModel>> GetDraftPageAsync(
        DraftFilterModel filter,
        IndexedPaginationModel page,
        CancellationToken ct)
    {
        // Two shapes, not one comparison: each reads its own partial index.
        var rows = filter.IsArchived
            ? DraftRows().Where(x => x.ArchivedAt != null)
            : DraftRows().Where(x => x.ArchivedAt == null);
        if (filter.Status?.ToText() is { } status) rows = rows.Where(x => x.Status == status);
        if (filter.SearchText.ToSearchPattern() is { } pattern)
            rows = rows.Where(x => EF.Functions.ILike(x.Title, pattern, ListQueryExtensions.Escape));
        return rows
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Json)
            .ToPageAsync(page, MarketingJson.Read<DraftModel>, ct);
    }

    public async Task<DraftModel?> FindDraftAsync(string id, CancellationToken ct)
    {
        var row = await db.Drafts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? null : MarketingJson.Read<DraftModel>(row.Json);
    }

    public async Task<DraftModel?> FindRevisionAsync(string id, int revision, CancellationToken ct)
    {
        var row = await db.DraftRevisions
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.DraftId == id && x.Revision == revision, ct);
        return row is null ? null : MarketingJson.Read<DraftModel>(row.Json);
    }

    public async Task<IReadOnlyList<DraftModel>> GetFirstRevisionsAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken ct)
    {
        var rows = await db.DraftRevisions
            .AsNoTracking()
            .Where(x => ids.Contains(x.DraftId) && x.Revision == 1)
            .ToDictionaryAsync(x => x.DraftId, x => x.Json, ct);
        return ids.Where(rows.ContainsKey).Select(id => MarketingJson.Read<DraftModel>(rows[id])).ToArray();
    }

    public async Task<DraftModel> SaveDraftAsync(
        DraftModel draft,
        int? expectedRevision,
        CancellationToken ct,
        IReadOnlyCollection<string>? requiredAssetIds = null)
    {
        await using var transaction = await db.Database.BeginNestedAsync(ct);
        if (requiredAssetIds is not null) await HoldAssetsAsync(requiredAssetIds, ct);
        if (expectedRevision is null)
        {
            await AddNewAsync([draft], ct);
        }
        else
        {
            var json = MarketingJson.Write(draft);
            var stored = await LockDraftAsync(draft.Id, ct);
            if (stored?.Revision != expectedRevision)
                throw new AppException(MarketingErrors.Conflict(
                    ConflictReasonConstants.StaleRevision,
                    "The draft changed. Reload it before saving."));
            RequireOpen(MarketingJson.Read<DraftModel>(stored.Json));
            await db.Drafts.Where(x => x.Id == draft.Id)
                .ExecuteUpdateAsync(
                    update => update.SetProperty(x => x.Revision, draft.Revision)
                        .SetProperty(x => x.ApprovedRevision, (int?)null)
                        .SetProperty(x => x.UpdatedAt, draft.UpdatedAt)
                        .SetProperty(x => x.Json, json),
                    ct);
            db.DraftRevisions.Add(Revision(draft, json));
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return draft;
    }

    public async Task CreateDraftRangeAsync(
        IReadOnlyCollection<DraftModel> drafts,
        IReadOnlyCollection<string> requiredAssetIds,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginNestedAsync(ct);
        await HoldAssetsAsync(requiredAssetIds, ct);
        await AddNewAsync(drafts, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<DraftModel> ApproveDraftAsync(string id, int expectedRevision, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var draft = await LockDraftModelAsync(id, ct);
        if (draft.Revision != expectedRevision)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.StaleRevision,
                "The draft changed. Review the current revision."));
        RequireOpen(draft);
        var approved = draft with { ApprovedRevision = expectedRevision, Status = DraftStatus.Approved };
        var json = MarketingJson.Write(approved);
        await db.Drafts.Where(x => x.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.ApprovedRevision, (int?)expectedRevision)
                .SetProperty(x => x.Json, json), ct);
        await transaction.CommitAsync(ct);
        return approved;
    }

    public async Task<DraftModel> ArchiveDraftAsync(string id, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var draft = await LockDraftModelAsync(id, ct);
        if (draft.ArchivedAt is not null) return draft;
        var instant = now.ToUnixTimeMilliseconds();
        // A past plan nobody queued was posted by hand, or never will be: it holds no draft back.
        var user = await db.Schedules.AsNoTracking()
            .Where(x => x.DraftId == id
                && (x.Status == ScheduleStatus.Queued
                    || x.Status == ScheduleStatus.Running
                    || x.Status == ScheduleStatus.Unknown
                    || x.Status == ScheduleStatus.Planned && x.ScheduledAt > instant))
            .OrderBy(x => x.ScheduledAt)
            .FirstOrDefaultAsync(ct);
        if (user is not null) throw new AppException(MarketingErrors.Conflict(
            ConflictReasonConstants.DraftPlanned,
            Explain(user)));
        var archived = await WriteArchiveMarkAsync(draft with { ArchivedAt = now.ToUniversalTime() }, ct);
        await transaction.CommitAsync(ct);
        return archived;
    }

    public async Task<DraftModel> RestoreDraftAsync(string id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var draft = await LockDraftModelAsync(id, ct);
        if (draft.ArchivedAt is null) return draft;
        var restored = await WriteArchiveMarkAsync(draft with { ArchivedAt = null }, ct);
        await transaction.CommitAsync(ct);
        return restored;
    }

    public async Task DeleteDraftAsync(string id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockDraftModelAsync(id, ct);
        var user = await db.Schedules.AsNoTracking()
            .Where(x => x.DraftId == id && x.Status != ScheduleStatus.Cancelled)
            .OrderBy(x => x.ScheduledAt)
            .FirstOrDefaultAsync(ct);
        if (user is not null) throw new AppException(MarketingErrors.Conflict(
            ConflictReasonConstants.DraftPlanned,
            Explain(user)));
        var receipt = ReceiptId(id);
        await db.DraftRevisions.Where(x => x.DraftId == id).ExecuteDeleteAsync(ct);
        await db.ExportFiles.Where(x => x.DraftId == id).ExecuteDeleteAsync(ct);
        // Without its receipt or mark, the same Studio export or Blog story can become a draft again.
        await db.Metadata.Where(x => x.Id == receipt).ExecuteDeleteAsync(ct);
        await db.AnnouncedStories.Where(x => x.DraftId == id).ExecuteDeleteAsync(ct);
        await db.Drafts.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public Task<string?> FindImportReceiptAsync(string exportId, CancellationToken ct)
    {
        var id = ReceiptId(exportId);
        return db.Metadata.AsNoTracking().Where(x => x.Id == id).Select(x => x.Json).SingleOrDefaultAsync(ct);
    }

    public async Task<bool> ImportDraftAsync(DraftModel draft, string receiptJson, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await HoldAssetsAsync(draft.MediaIds, ct);
        var receiptId = ReceiptId(draft.Id);
        // The receipt goes first: a parallel import of the same export waits on it, then finds this one done.
        var receipt = await db.AddIfAbsentAsync(
            x => x.Id == receiptId,
            new MetadataRecord { Id = receiptId, Json = receiptJson },
            "pk_metadata",
            ct);
        if (receipt.Action != UpsertAction.Inserted)
        {
            db.ChangeTracker.Clear();
            return false;
        }

        var json = MarketingJson.Write(draft);
        // A draft without a receipt is what an import cut off between two saves left; it stays the first one.
        var row = await db.AddIfAbsentAsync(
            x => x.Id == draft.Id,
            Row(draft, json),
            "pk_drafts",
            ct);
        var isNew = row.Action == UpsertAction.Inserted;
        if (isNew)
        {
            db.DraftRevisions.Add(Revision(draft, json));
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return isNew;
    }

    public async Task<IReadOnlyList<ScheduleModel>> GetSchedulesAsync(CancellationToken ct)
    {
        var rows = await ScheduleRows().OrderBy(x => x.ScheduledAt).ThenBy(x => x.Id).ToListAsync(ct);
        return rows.Select(ToModel).ToArray();
    }

    public async Task<IReadOnlyList<ScheduleModel>> GetSchedulesAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken ct)
    {
        var rows = await ScheduleRows().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        return ids.Where(rows.ContainsKey).Select(id => ToModel(rows[id])).ToArray();
    }

    public async Task<IReadOnlyList<ScheduleModel>> GetLatestSchedulesAsync(int limit, CancellationToken ct)
    {
        var rows = await ScheduleRows()
            .OrderByDescending(x => x.ScheduledAt)
            .ThenBy(x => x.Id)
            .Take(limit)
            .ToListAsync(ct);
        return rows.OrderBy(x => x.ScheduledAt).ThenBy(x => x.Id, StringComparer.Ordinal).Select(ToModel).ToArray();
    }

    public async Task<IReadOnlyList<ScheduleModel>> GetOverdueSchedulesAsync(
        DateTimeOffset now,
        int limit,
        CancellationToken ct)
    {
        var instant = now.ToUniversalTime();
        var planned = ScheduleStatus.Planned.ToText();
        var rows = await ScheduleRows()
            .Where(x => x.Status == planned && x.ScheduledAt < instant)
            .OrderBy(x => x.ScheduledAt)
            .ThenBy(x => x.Id)
            .Take(limit)
            .ToListAsync(ct);
        return rows.Select(ToModel).ToArray();
    }

    public async Task<ScheduleModel?> FindScheduleAsync(string id, CancellationToken ct)
    {
        var row = await ScheduleRows().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? null : ToModel(row);
    }

    public Task<PageDto<ScheduleModel>> GetSchedulePageAsync(
        ScheduleFilterModel filter,
        IndexedPaginationModel page,
        CancellationToken ct)
    {
        var rows = ScheduleRows();
        if (filter.From?.ToUniversalTime() is { } from) rows = rows.Where(x => x.ScheduledAt >= from);
        if (filter.To?.ToUniversalTime() is { } to) rows = rows.Where(x => x.ScheduledAt < to);
        if (filter.Status?.ToText() is { } status) rows = rows.Where(x => x.Status == status);
        if (filter.Channel?.ToText() is { } channel) rows = rows.Where(x => x.Channel == channel);
        if (!string.IsNullOrWhiteSpace(filter.DraftId)) rows = rows.Where(x => x.DraftId == filter.DraftId);
        return rows
            .OrderByDescending(x => x.ScheduledAt)
            .ThenBy(x => x.Id)
            .ToPageAsync(page, ToModel, ct);
    }

    public async Task<ScheduleModel> ScheduleAsync(ScheduleModel schedule, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginNestedAsync(ct);
        var revision = schedule.DraftRevision;
        var draft = await LockDraftAsync(schedule.DraftId, ct);
        if (draft is not null && draft.Revision != revision)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.StaleRevision,
                "The draft changed. Approve its current revision before scheduling."));
        if (draft?.ApprovedRevision != revision)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.DraftNotApproved,
                "Approve the current draft revision before scheduling."));
        RequireOpen(MarketingJson.Read<DraftModel>(draft.Json));
        var at = schedule.ScheduledAt.ToUnixTimeMilliseconds();
        var saved = await db.AddIfAbsentAsync(
            x => x.DraftId == schedule.DraftId
                && x.DraftRevision == revision
                && x.Channel == schedule.Channel
                && x.ScheduledAt == at
                && x.Status != ScheduleStatus.Cancelled,
            new ScheduleRecord
            {
                Id = schedule.Id,
                DraftId = schedule.DraftId,
                DraftRevision = revision,
                Channel = schedule.Channel,
                ScheduledAt = at,
                Status = schedule.Status,
                Json = MarketingJson.Write(schedule),
            },
            LiveSlotIndex,
            ct);
        db.ChangeTracker.Clear();
        if (saved.Action != UpsertAction.Inserted) throw TakenSlot();
        await transaction.CommitAsync(ct);
        return schedule;
    }

    public async Task<ScheduleModel> MoveScheduleAsync(
        string id,
        DateTimeOffset expectedAt,
        DateTimeOffset scheduledAt,
        DateTimeOffset now,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var row = await LockScheduleAsync(id, ct);
        var operation = await FindOperationAsync(id, ct);
        if (row.Status == ScheduleStatus.Cancelled)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.PlanCancelled,
                "This plan was cancelled. Plan the post again."));
        if (row.Status is not (ScheduleStatus.Planned or ScheduleStatus.Queued)
            || operation is { Status: not (PublicationStatus.Queued or PublicationStatus.Held) }
            || operation?.DispatchStartedAt is not null)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.DeliveryStarted,
                    "This plan's delivery has started or ended. Plan the post again."));
        var at = scheduledAt.ToUniversalTime();
        var due = at.ToUnixTimeMilliseconds();
        var plan = MarketingJson.Read<ScheduleModel>(row.Json);
        if (row.ScheduledAt != expectedAt.ToUnixTimeMilliseconds())
            // A move sent again after a lost answer finds its plan where it asked for it.
            return row.ScheduledAt == due
                ? plan
                : throw new AppException(MarketingErrors.ScheduleChanged(plan.ScheduledAt));
        RequireOpen(await LockDraftModelAsync(row.DraftId, ct));
        var moved = plan with { ScheduledAt = at };
        var json = MarketingJson.Write(moved);
        try
        {
            await db.Schedules.Where(x => x.Id == id)
                .ExecuteUpdateAsync(
                    update => update.SetProperty(x => x.ScheduledAt, due).SetProperty(x => x.Json, json),
                    ct);
        }
        catch (PostgresException exception) when (IsTakenSlot(exception))
        {
            throw TakenSlot();
        }
        if (operation is not null) await MoveOperationAsync(operation, at, now, ct);
        await transaction.CommitAsync(ct);
        return moved;
    }

    public async Task<ScheduleModel> CancelScheduleAsync(
        string id,
        DateTimeOffset expectedAt,
        CancellationToken ct)
    {
        // The delivery side cancels inside its own transaction, where this read-then-write must take part.
        await using var transaction = await db.Database.BeginNestedAsync(ct);
        var row = await LockScheduleAsync(id, ct);
        var plan = MarketingJson.Read<ScheduleModel>(row.Json);
        if (row.Status == ScheduleStatus.Cancelled) return plan;
        if (row.ScheduledAt != expectedAt.ToUnixTimeMilliseconds())
            throw new AppException(MarketingErrors.ScheduleChanged(plan.ScheduledAt));
        if (row.Status != ScheduleStatus.Planned || await FindOperationAsync(id, ct) is not null)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.PlanQueued,
                    "This plan was queued for delivery meanwhile. Reload before cancelling."));
        var cancelled = plan with
        {
            Status = ScheduleStatus.Cancelled,
            Message = "Cancelled before anything was sent.",
        };
        var json = MarketingJson.Write(cancelled);
        await db.Schedules.Where(x => x.Id == id)
            .ExecuteUpdateAsync(
                update =>
                    update.SetProperty(x => x.Status, ScheduleStatus.Cancelled).SetProperty(x => x.Json, json),
                ct);
        await transaction.CommitAsync(ct);
        return cancelled;
    }

    /// <summary>Reads every draft with the fields its document holds for filters and order.</summary>
    private IQueryable<DraftReadProjection> DraftRows()
    {
        return db.Database.SqlQuery<DraftReadProjection>(
            $"""
             SELECT
                 id,
                 json::text AS json,
                 json ->> 'title' AS title,
                 json ->> 'status' AS status,
                 updated_at,
                 archived_at
             FROM marketing.drafts
             """);
    }

    /// <summary>Reads every plan, with its revision's title where the plan itself holds none.</summary>
    private IQueryable<ScheduleReadProjection> ScheduleRows()
    {
        return db.Database.SqlQuery<ScheduleReadProjection>(
            $"""
             SELECT
                 plan.id,
                 plan.draft_id,
                 plan.channel,
                 plan.status,
                 plan.scheduled_at,
                 plan.json::text AS json,
                 COALESCE(plan.json ->> 'draftTitle', revision.json ->> 'title') AS draft_title
             FROM marketing.schedules AS plan
             LEFT JOIN marketing.draft_revisions AS revision
                 ON revision.draft_id = plan.draft_id
                 AND revision.revision = plan.draft_revision
             """);
    }

    private static ScheduleModel ToModel(ScheduleReadProjection row)
    {
        return MarketingJson.Read<ScheduleModel>(row.Json) with { DraftTitle = row.DraftTitle };
    }

    /// <summary>Holds a draft's row until the transaction ends; none for an unknown id.</summary>
    private async Task<DraftRecord?> LockDraftAsync(string id, CancellationToken ct)
    {
        var rows = await RelationalQueryableExtensions
            .FromSql(db.Drafts, $"SELECT * FROM marketing.drafts WHERE id = {id} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    private async Task<DraftModel> LockDraftModelAsync(string id, CancellationToken ct)
    {
        var row = await LockDraftAsync(id, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Draft not found."));
        return MarketingJson.Read<DraftModel>(row.Json);
    }

    /// <summary>Holds a plan's row until the transaction ends, ahead of its delivery's.</summary>
    private async Task<ScheduleRecord> LockScheduleAsync(string id, CancellationToken ct)
    {
        var rows = await RelationalQueryableExtensions
            .FromSql(db.Schedules, $"SELECT * FROM marketing.schedules WHERE id = {id} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(ct);
        return rows.SingleOrDefault()
            ?? throw new AppException(MarketingErrors.NotFound("Schedule not found."));
    }

    /// <summary>Holds the named assets until the transaction ends; refuses a missing or archived one.</summary>
    private async Task HoldAssetsAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        var named = ids.Distinct().Order(StringComparer.Ordinal).ToArray();
        var open = await db.Database.SqlQuery<bool>(
            $"""
             SELECT (json ->> 'archivedAt') IS NULL AS "Value"
             FROM marketing.assets
             WHERE id = ANY({named})
             ORDER BY id
             FOR SHARE
             """).ToListAsync(ct);
        if (open.Count < named.Length)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.ImageMissing,
                "A selected image no longer exists. Choose another one."));
        if (open.Contains(false))
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ImageArchived,
                    "A selected image is archived. Restore it, or choose another one."));
    }

    private Task<PublicationOperationRecord?> FindOperationAsync(string scheduleId, CancellationToken ct)
    {
        return db.PublicationOperations.AsNoTracking().SingleOrDefaultAsync(x => x.ScheduleId == scheduleId, ct);
    }

    /// <summary>Moves a waiting or held delivery to its plan's new time, with all its attempts again.</summary>
    private async Task MoveOperationAsync(
        PublicationOperationRecord operation,
        DateTimeOffset at,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var current = MarketingJson.Read<PublicationOperationModel>(operation.Json);
        var isRetrying = current.NextAttemptAt is not null;
        var moved = current with
        {
            DueAt = at,
            NextAttemptAt = null,
            Phase = isRetrying ? "authorized" : current.Phase,
            Message = isRetrying ? "The post goes out at its new time." : current.Message,
            // The provider drops an upload after a while, so the new time starts with a fresh one.
            Receipt = current.Receipt is { Stage: "media_uploaded" } ? null : current.Receipt,
            UpdatedAt = now,
        };
        var json = MarketingJson.Write(moved);
        var due = at.ToUnixTimeMilliseconds();
        var updated = await db.PublicationOperations
            .Where(x => x.Id == operation.Id && x.Status == operation.Status)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(x => x.DueAt, due)
                    .SetProperty(x => x.Attempts, 0)
                    .SetProperty(x => x.Json, json),
                ct);
        if (updated != 1)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.DeliveryStarted,
                "Delivery has started; the plan can no longer be moved."));
    }

    private async Task<DraftModel> WriteArchiveMarkAsync(DraftModel draft, CancellationToken ct)
    {
        var json = MarketingJson.Write(draft);
        await db.Drafts.Where(x => x.Id == draft.Id)
            .ExecuteUpdateAsync(
                update => update.SetProperty(x => x.ArchivedAt, draft.ArchivedAt).SetProperty(x => x.Json, json),
                ct);
        return draft;
    }

    /// <summary>Writes new drafts with their first revisions; one the store refused never lands later.</summary>
    private async Task AddNewAsync(IReadOnlyCollection<DraftModel> drafts, CancellationToken ct)
    {
        foreach (var draft in drafts)
        {
            var json = MarketingJson.Write(draft);
            db.Drafts.Add(Row(draft, json));
            db.DraftRevisions.Add(Revision(draft, json));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private static DraftRecord Row(DraftModel draft, string json)
    {
        return new DraftRecord
        {
            Id = draft.Id,
            Revision = draft.Revision,
            Json = json,
            UpdatedAt = draft.UpdatedAt,
            ArchivedAt = draft.ArchivedAt,
        };
    }

    private static DraftRevisionRecord Revision(DraftModel draft, string json)
    {
        return new DraftRevisionRecord
        {
            Id = $"{draft.Id}:{draft.Revision}",
            DraftId = draft.Id,
            Revision = draft.Revision,
            Json = json,
        };
    }

    private static void RequireOpen(DraftModel draft)
    {
        if (draft.ArchivedAt is not null)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.DraftArchived,
                "This post is archived. Restore it first."));
    }

    /// <summary>Names the plan that holds a draft back, and what to do about it.</summary>
    private static string Explain(ScheduleRecord plan)
    {
        var at = TimeZoneInfo
            .ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(plan.ScheduledAt), TashkentCalendar.Zone)
            .ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);
        var advice = plan.Status switch
        {
            ScheduleStatus.Planned or ScheduleStatus.Queued => "Cancel that plan first.",
            ScheduleStatus.Running or ScheduleStatus.Unknown => "Settle that delivery first.",
            _ => "Archive the post instead: its history needs it.",
        };
        return $"A {plan.Channel.ToText()} plan for {at} (Tashkent, {plan.Status.ToText()}) uses this post. {advice}";
    }

    private static string ReceiptId(string exportId) => "setting:creative-export:" + exportId;

    private static bool IsTakenSlot(PostgresException cause) =>
        cause is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: LiveSlotIndex };

    private static AppException TakenSlot() =>
        new(MarketingErrors.Conflict(
            ConflictReasonConstants.SlotTaken,
            "This draft is already planned for this channel and time."));
}
