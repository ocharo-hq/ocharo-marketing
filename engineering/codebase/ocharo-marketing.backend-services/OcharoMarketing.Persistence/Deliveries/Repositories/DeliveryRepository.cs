using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Deliveries.Repositories;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Application.Providers.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Deliveries;
using OcharoMarketing.Domain.Deliveries.Entities;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Persistence.Deliveries.Repositories;

/// <summary>Persists explicit delivery authorization and observations with conditional row ownership.</summary>
/// <remarks>A write to a plan and its operation locks the plan's row first, then the operation's.</remarks>
public sealed class DeliveryRepository(OcharoMarketingDbContext db, IPostRepository posts) : IDeliveryRepository
{
    /// <summary>How many of a post's observations its history returns.</summary>
    private const int MaximumHistory = 250;

    public Task<DeliveryConnectionRecord?> FindConnectionAsync(string id, CancellationToken ct) =>
        db.DeliveryConnections.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);

    public async Task<int> RevokeConnectionAsync(
        string id,
        string message,
        DateTimeOffset now,
        CancellationToken ct)
    {
        await db.DeliveryConnections.Where(x => x.Id == id).ExecuteUpdateAsync(update => update
            .SetProperty(x => x.Revision, x => x.Revision + 1)
            .SetProperty(x => x.VerificationStatus, ConnectionVerificationStatus.VerificationFailed)
            .SetProperty(x => x.SafeMessage, message), ct);
        return await HoldAsync(
            x => x.ConnectionId == id,
            "The account's verification was revoked. Verify it, then queue this post again.",
            now,
            ct);
    }

    public async Task<VerifiedConnectionModel> SaveVerifiedConnectionAsync(
        DeliveryIdentityModel identity,
        string stamp,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var id = identity.ConnectionId;
        var row = await db.DeliveryConnections.SingleOrDefaultAsync(x => x.Id == id, ct);
        var unchanged = row is { VerificationStatus: ConnectionVerificationStatus.Verified }
            && row.ConfigurationStamp == stamp
            && IsSameIdentity(MarketingJson.Read<DeliveryIdentityModel>(row.Json), identity);
        if (row is null) { row = new() { Id = id }; db.DeliveryConnections.Add(row); }
        var saved = identity with { Revision = unchanged ? row.Revision : row.Revision + 1 };
        row.VerificationStatus = ConnectionVerificationStatus.Verified;
        row.SafeMessage = "Account and destination verified.";
        row.Revision = saved.Revision; row.ConfigurationStamp = stamp; row.Json = MarketingJson.Write(saved);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ConnectionChanged,
                    "Account verification changed concurrently. Reload the connection before verifying again."));
        }
        catch (DbUpdateException)
        {
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ConnectionChanged,
                    "Another account verification is being saved. Reload the connection before verifying again."));
        }
        if (unchanged) return new(saved, 0);

        var held = await HoldAsync(
            x => x.ConnectionId == id && x.ConnectionRevision != saved.Revision,
            "The verified account changed. Review it, then queue this post again.",
            now,
            ct);
        return new(saved, held);
    }

    /// <summary>Tells whether a verification proves what the stored one did: account, channel and abilities.</summary>
    private static bool IsSameIdentity(DeliveryIdentityModel stored, DeliveryIdentityModel identity) =>
        stored.AccountId == identity.AccountId
        && stored.DestinationId == identity.DestinationId
        && !stored.Capabilities.Except(identity.Capabilities).Any();

    public async Task<ScheduleModel?> FindScheduleAsync(string id, CancellationToken ct)
    {
        var json = await db.Schedules
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.Json)
            .SingleOrDefaultAsync(ct);
        return json is null ? null : MarketingJson.Read<ScheduleModel>(json);
    }

    public async Task<PublicationOperationModel?> FindOperationAsync(string scheduleId, CancellationToken ct)
    {
        var json = await db.PublicationOperations
            .AsNoTracking()
            .Where(x => x.ScheduleId == scheduleId)
            .Select(x => x.Json)
            .SingleOrDefaultAsync(ct);
        return json is null ? null : MarketingJson.Read<PublicationOperationModel>(json);
    }

    public async Task<PublicationOperationModel> QueueAsync(
        PublicationOperationModel operation,
        string stamp,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var due = operation.DueAt.ToUnixTimeMilliseconds();
        // A plan moved since the caller read it would go out at its old time, so it is refused too.
        var touched = await db.Schedules
            .Where(x => x.Id == operation.ScheduleId
                && x.Status == ScheduleStatus.Planned
                && x.ScheduledAt == due)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Status, ScheduleStatus.Planned), ct);
        var existing = await FindOperationAsync(operation.ScheduleId, ct);
        if (existing is not null)
        {
            if (existing.Id == operation.Id && existing.ConnectionId == operation.ConnectionId
                && existing.ConnectionRevision == operation.ConnectionRevision
                    && existing.Snapshot.Draft.Revision == operation.Snapshot.Draft.Revision)
                return existing;
            if (existing.Id == operation.Id) throw ReusedId();
            if (!existing.CanQueueAgain || existing.PriorAttempts.Any(x => x.OperationId == operation.Id))
                throw new AppException(
                    MarketingErrors.Conflict(
                        ConflictReasonConstants.PlanQueued,
                        "This plan already has a publication operation. Create a new plan for fresh authorization."));
        }
        if (touched != 1) throw await ExplainClosedPlanAsync(operation, ct);
        if (existing is not null)
        {
            await db.PublicationOperations.Where(x => x.Id == existing.Id).ExecuteDeleteAsync(ct);
            operation = operation with { PriorAttempts = [.. existing.PriorAttempts, AttemptOf(existing)] };
        }
        if (await db.PublicationOperations.AnyAsync(x => x.Id == operation.Id, ct)) throw ReusedId();
        var revision = operation.Snapshot.Draft.Revision;
        if (
            await db.Drafts.Where(
                x => x.Id == operation.Snapshot.Draft.Id
                    && x.Revision == revision
                    && x.ApprovedRevision == revision
                    && x.ArchivedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.ApprovedRevision, (int?)revision), ct) != 1)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.DraftNotApproved,
                    "The post was archived or changed. Review and approve it, then create a new plan."));
        // The write locks the connection, so a revocation either sees this operation or refuses it here.
        if (
            await db.DeliveryConnections.Where(
                x =>
                    x.Id == operation.ConnectionId
                        && x.Revision == operation.ConnectionRevision
                        && x.VerificationStatus == ConnectionVerificationStatus.Verified
                        && x.ConfigurationStamp == stamp)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Revision, x => x.Revision), ct) != 1)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ConnectionChanged,
                    "The verified connection changed before queue authorization."));
        db.PublicationOperations.Add(
            new() { Id = operation.Id, ScheduleId = operation.ScheduleId, Provider = operation.Provider,
            ConnectionId = operation.ConnectionId,
            ConnectionRevision = operation.ConnectionRevision,
            ConfigurationStamp = stamp,
            Status = PublicationStatus.Queued,
            DueAt = due,
            Json = MarketingJson.Write(operation) });
        await MirrorScheduleAsync(operation, ct);
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return operation;
    }

    /// <summary>Tells why a plan the caller read as open takes no delivery now: moved, or closed.</summary>
    private async Task<AppException> ExplainClosedPlanAsync(PublicationOperationModel operation, CancellationToken ct)
    {
        var plan = await FindScheduleAsync(operation.ScheduleId, ct);
        return new AppException(plan is { Status: ScheduleStatus.Planned } && plan.ScheduledAt != operation.DueAt
            ? MarketingErrors.ScheduleChanged(plan.ScheduledAt)
            : MarketingErrors.Conflict(
                ConflictReasonConstants.PlanNotQueueable,
                "The plan is no longer open for queueing. Reload it."));
    }

    private static AppException ReusedId() => new(MarketingErrors.Conflict(
        ConflictReasonConstants.OperationReused,
        "This operation id already names another delivery. Queue the plan under a new id."));

    private static PublicationAttemptModel AttemptOf(PublicationOperationModel operation)
    {
        return new(
            operation.Id,
            operation.Status,
            operation.AuthorizedAt,
            operation.UpdatedAt,
            operation.Message,
            operation.Receipt);
    }

    public async Task RecoverExpiredAsync(DateTimeOffset now, CancellationToken ct)
    {
        var timestamp = now.ToUnixTimeMilliseconds();
        var abandoned = await db.PublicationOperations
            .AsNoTracking()
            .Where(x => x.Status == PublicationStatus.Running && x.LeaseExpiresAt <= timestamp)
            .ToListAsync(ct);
        foreach (var seen in abandoned)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (await LockOperationAsync(seen, ct) is not { Status: PublicationStatus.Running } row
                || row.LeaseExpiresAt > timestamp) continue;
            var status = row.DispatchStartedAt is null ? PublicationStatus.Queued : PublicationStatus.Unknown;
            var model = MarketingJson.Read<PublicationOperationModel>(row.Json) with { Status = status,
                Phase = status == PublicationStatus.Unknown ? "reconciliation_required" : "authorized", UpdatedAt = now,
                Message = status == PublicationStatus.Unknown
                    ? "Delivery was interrupted after dispatch began. Check the channel, then confirm whether the post "
                        + "went out; it is never sent again by itself."
                    : "Recovered an unstarted operation." };
            await db.PublicationOperations.Where(x => x.Id == row.Id).ExecuteUpdateAsync(
                update => update
                    .SetProperty(x => x.Status, status)
                    .SetProperty(x => x.Json, MarketingJson.Write(model))
                    .SetProperty(x => x.ClaimToken, (string?)null)
                    .SetProperty(x => x.LeaseExpiresAt, (long?)null),
                ct);
            await MirrorScheduleAsync(model, ct);
            await transaction.CommitAsync(ct);
        }
    }

    public async Task<PublicationClaim?> ClaimDueAsync(DateTimeOffset now, TimeSpan lease, CancellationToken ct)
    {
        var timestamp = now.ToUnixTimeMilliseconds();
        var candidate = await db.PublicationOperations
            .AsNoTracking()
            .Where(x => x.Status == PublicationStatus.Queued && x.DueAt <= timestamp)
            .Where(HasLivePlan())
            .OrderBy(x => x.DueAt).FirstOrDefaultAsync(ct);
        if (candidate is null) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // The plan may have moved, been cancelled, or gone to another worker since: only what was read is claimed.
        if (await LockOperationAsync(candidate, ct) is not { Status: PublicationStatus.Queued } row
            || row.DueAt != candidate.DueAt
            || row.Attempts != candidate.Attempts
            || !await db.PublicationOperations.Where(x => x.Id == row.Id).AnyAsync(HasLivePlan(), ct)) return null;
        var token = Guid.NewGuid().ToString("N");
        var attempt = row.Attempts + 1;
        var running = MarketingJson.Read<PublicationOperationModel>(row.Json) with
        {
            Status = PublicationStatus.Running,
            Phase = "claimed",
            NextAttemptAt = null,
            UpdatedAt = now,
        };
        await db.PublicationOperations.Where(x => x.Id == row.Id).ExecuteUpdateAsync(
            update => update
                .SetProperty(x => x.Status, PublicationStatus.Running)
                .SetProperty(x => x.ClaimToken, token)
                .SetProperty(x => x.LeaseExpiresAt, now.Add(lease).ToUnixTimeMilliseconds())
                .SetProperty(x => x.Attempts, attempt)
                .SetProperty(x => x.Json, MarketingJson.Write(running)),
            ct);
        await MirrorScheduleAsync(running, ct);
        await transaction.CommitAsync(ct);
        return new(row.Id, token, running, lease, attempt);
    }

    public async Task<bool> ConnectionMatchesAsync(PublicationClaim claim, string stamp, CancellationToken ct) =>
        await db.PublicationOperations.AnyAsync(x => x.Id == claim.Id && x.ConfigurationStamp == stamp, ct)
        && await db.DeliveryConnections.AnyAsync(
            x =>
                x.Id == claim.Operation.ConnectionId
                    && x.Revision == claim.Operation.ConnectionRevision
                    && x.VerificationStatus == ConnectionVerificationStatus.Verified
                    && x.ConfigurationStamp == stamp,
            ct);

    public Task MarkDispatchAsync(PublicationClaim claim, DateTimeOffset now, CancellationToken ct) =>
        UpdateClaimAsync(
            claim,
            model =>
                model with
                {
                    Phase = "dispatch_started",
                    DispatchStartedAt = model.DispatchStartedAt ?? now,
                    UpdatedAt = now
                },
            now,
            false,
            ct);

    public Task CheckpointAsync(
        PublicationClaim claim,
        ProviderReceipt receipt,
        DateTimeOffset now,
        CancellationToken ct) =>
        UpdateClaimAsync(
            claim,
            model => model with { Phase = receipt.Stage, Receipt = receipt, UpdatedAt = now },
            now,
            false,
            ct);

    public Task FinishAsync(
        PublicationClaim claim,
        PublicationStatus status,
        string message,
        ProviderReceipt? receipt,
        DateTimeOffset now,
        CancellationToken ct) =>
        UpdateClaimAsync(
            claim,
            model =>
                model with
                {
                    Status = status,
                    Phase = status.ToText(),
                    Message = message,
                    // A held operation sent nothing, so it keeps no trace of a dispatch.
                    DispatchStartedAt = status == PublicationStatus.Held ? null : model.DispatchStartedAt,
                    Receipt = status == PublicationStatus.Held ? receipt : receipt ?? model.Receipt,
                    UpdatedAt = now
                },
            now,
            true,
            ct);

    public Task ReleaseAsync(
        PublicationClaim claim,
        DateTimeOffset? nextAttemptAt,
        string message,
        ProviderReceipt? resume,
        DateTimeOffset now,
        CancellationToken ct) =>
        UpdateClaimAsync(
            claim,
            model =>
                model with
                {
                    Status = PublicationStatus.Queued,
                    Phase = nextAttemptAt is null ? "authorized" : "retry_scheduled",
                    Message = message,
                    DispatchStartedAt = null,
                    NextAttemptAt = nextAttemptAt,
                    Receipt = resume,
                    UpdatedAt = now
                },
            now,
            true,
            ct);

    private async Task UpdateClaimAsync(
        PublicationClaim claim,
        Func<PublicationOperationModel, PublicationOperationModel> transform,
        DateTimeOffset now,
        bool release,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockScheduleAsync(claim.Operation.ScheduleId, ct);
        var row = await db.PublicationOperations.AsNoTracking().SingleAsync(x => x.Id == claim.Id, ct);
        var model = transform(MarketingJson.Read<PublicationOperationModel>(row.Json));
        var changed = await db.PublicationOperations.Where(
            x =>
                x.Id == claim.Id
                    && x.Status == PublicationStatus.Running
                    && x.ClaimToken == claim.ClaimToken
                    && x.LeaseExpiresAt > now.ToUnixTimeMilliseconds())
            .ExecuteUpdateAsync(
                update =>
                    update.SetProperty(x => x.Status, model.Status).SetProperty(x => x.Json, MarketingJson.Write(model))
                .SetProperty(
                    x => x.DispatchStartedAt,
                    model.DispatchStartedAt == null
                        ? (long?)null
                        : model.DispatchStartedAt.Value.ToUnixTimeMilliseconds())
                .SetProperty(x => x.DueAt, (model.NextAttemptAt ?? model.DueAt).ToUnixTimeMilliseconds())
                .SetProperty(x => x.ClaimToken, release ? null : claim.ClaimToken)
                .SetProperty(
                    x => x.LeaseExpiresAt,
                    release ? (long?)null : now.Add(claim.Lease).ToUnixTimeMilliseconds()),
                ct);
        if (changed != 1)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.ClaimLost,
                "The publication worker no longer owns this operation."));
        await MirrorScheduleAsync(model, ct); await transaction.CommitAsync(ct);
    }

    public async Task HoldQueuedAsync(string? provider, string message, DateTimeOffset now, CancellationToken ct) =>
        await HoldAsync(x => provider == null || x.Provider == provider, message, now, ct);

    /// <summary>Holds the queued operations a filter selects and returns how many it held.</summary>
    private async Task<int> HoldAsync(
        Expression<Func<PublicationOperationRecord, bool>> filter,
        string message,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var rows = await db.PublicationOperations
            .AsNoTracking()
            .Where(x => x.Status == PublicationStatus.Queued)
            .Where(filter)
            .ToListAsync(ct);
        var count = 0;
        foreach (var seen in rows)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (await LockOperationAsync(seen, ct) is not { Status: PublicationStatus.Queued } row) continue;
            var held = MarketingJson.Read<PublicationOperationModel>(row.Json) with
            {
                Status = PublicationStatus.Held,
                Phase = "authorization_revoked",
                Message = message,
                NextAttemptAt = null,
                UpdatedAt = now,
            };
            await db.PublicationOperations.Where(x => x.Id == row.Id).ExecuteUpdateAsync(
                update => update
                    .SetProperty(x => x.Status, PublicationStatus.Held)
                    .SetProperty(x => x.Json, MarketingJson.Write(held)),
                ct);
            await MirrorScheduleAsync(held, ct);
            await transaction.CommitAsync(ct);
            count++;
        }
        return count;
    }

    public async Task<ScheduleModel> CancelAsync(
        string scheduleId,
        DateTimeOffset expectedAt,
        DateTimeOffset now,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Under this lock no queue action can add an operation the read below misses.
        await LockScheduleAsync(scheduleId, ct);
        var row = await db.PublicationOperations
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.ScheduleId == scheduleId, ct);
        if (row is null)
        {
            var alone = await posts.CancelScheduleAsync(scheduleId, expectedAt, ct);
            await transaction.CommitAsync(ct);
            return alone;
        }
        var plan = (await FindScheduleAsync(scheduleId, ct))!;
        if (plan.Status == ScheduleStatus.Cancelled) return plan;
        if (plan.ScheduledAt.ToUnixTimeMilliseconds() != expectedAt.ToUnixTimeMilliseconds())
            throw new AppException(MarketingErrors.ScheduleChanged(plan.ScheduledAt));
        var cancelled = MarketingJson.Read<PublicationOperationModel>(
            row.Json) with
            {
                Status = PublicationStatus.Cancelled,
                Phase = "cancelled",
                Message = "Cancelled before dispatch. No unsend was attempted.",
                NextAttemptAt = null,
                UpdatedAt = now
            };
        var changed = await db.PublicationOperations.Where(
            x =>
                x.Id == row.Id
                    && (
                        x.Status == PublicationStatus.Queued
                            || x.Status == PublicationStatus.Held
                            || x.Status == PublicationStatus.Running && x.DispatchStartedAt == null))
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(x => x.Status, PublicationStatus.Cancelled)
                        .SetProperty(x => x.Json, MarketingJson.Write(cancelled))
                .SetProperty(x => x.ClaimToken, (string?)null).SetProperty(x => x.LeaseExpiresAt, (long?)null), ct);
        if (changed != 1)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.DeliveryStarted,
                    "Dispatch has started or this operation is terminal. Cancellation cannot unsend it."));
        await MirrorScheduleAsync(cancelled, ct); await transaction.CommitAsync(ct);
        return (await FindScheduleAsync(scheduleId, ct))!;
    }

    /// <summary>Keeps the operations of plans not cancelled; an earlier release could cancel a plan alone.</summary>
    private Expression<Func<PublicationOperationRecord, bool>> HasLivePlan() =>
        operation => !db.Schedules.Any(
            plan => plan.Id == operation.ScheduleId && plan.Status == ScheduleStatus.Cancelled);

    /// <summary>Locks a plan's row until the transaction ends.</summary>
    private Task LockScheduleAsync(string id, CancellationToken ct) =>
        db.Database
            .SqlQuery<int>($"""SELECT 1 AS "Value" FROM marketing.schedules WHERE id = {id} FOR UPDATE""")
            .ToListAsync(ct);

    /// <summary>Locks an operation with its plan and reads it anew; what was seen before may be out of date.</summary>
    private async Task<PublicationOperationRecord?> LockOperationAsync(
        PublicationOperationRecord seen,
        CancellationToken ct)
    {
        await LockScheduleAsync(seen.ScheduleId, ct);
        var rows = await RelationalQueryableExtensions
            .FromSql(
                db.PublicationOperations,
                $"SELECT * FROM marketing.publication_operations WHERE id = {seen.Id} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    /// <summary>Shows a delivery's state on its plan; a cancelled plan stays cancelled.</summary>
    private async Task MirrorScheduleAsync(PublicationOperationModel operation, CancellationToken ct)
    {
        var schedule = await FindScheduleAsync(operation.ScheduleId, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Plan not found."));
        var model = schedule with
        {
            Status = schedule.Status == ScheduleStatus.Cancelled
                ? ScheduleStatus.Cancelled
                : operation.Status.ToScheduleStatus(),
            Message = operation.Message,
            ExternalId = operation.Status == PublicationStatus.Published
                ? operation.Receipt?.ExternalId
                : schedule.ExternalId,
            DraftTitle = operation.Snapshot.Draft.Title };
        await db.Schedules
            .Where(x => x.Id == operation.ScheduleId)
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(x => x.Status, model.Status)
                        .SetProperty(x => x.Json, MarketingJson.Write(model)),
                ct);
    }

    public async Task<PublicationOperationModel> ApplyReconciliationAsync(
        string scheduleId,
        string expectedReceiptId,
        string connectionId,
        int connectionRevision,
        string stamp,
        ProviderReceipt? verifiedReceipt,
        string message,
        DateTimeOffset now,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (
            await db.DeliveryConnections.Where(
                x =>
                    x.Id == connectionId
                        && x.Revision == connectionRevision
                        && x.ConfigurationStamp == stamp
                        && x.VerificationStatus == ConnectionVerificationStatus.Verified)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Revision, connectionRevision), ct) != 1)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ConnectionChanged,
                    "The verified account changed during receipt reconciliation."));
        await LockScheduleAsync(scheduleId, ct);
        var row = await db.PublicationOperations.AsNoTracking().SingleAsync(x => x.ScheduleId == scheduleId, ct);
        var previous = MarketingJson.Read<PublicationOperationModel>(row.Json);
        if (previous.Status == PublicationStatus.Published && previous.Receipt?.ExternalId == expectedReceiptId)
            return previous;
        if (!previous.CanReconcile
            || previous.Receipt?.ExternalId != expectedReceiptId
            || previous.ConnectionId != connectionId)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ReceiptMissing,
                    "This operation no longer has the selected candidate receipt."));
        var updated = previous with
        {
            Status = verifiedReceipt is null ? PublicationStatus.Unknown : PublicationStatus.Published,
            Phase = verifiedReceipt is null ? "reconciliation_required" : "reconciled",
            Receipt = verifiedReceipt ?? previous.Receipt, Message = message, UpdatedAt = now };
        if (await db.PublicationOperations
                .Where(x => x.Id == row.Id && x.Status == PublicationStatus.Unknown && x.Json == row.Json)
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(x => x.Status, updated.Status)
                        .SetProperty(x => x.Json, MarketingJson.Write(updated)),
                ct) != 1)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.DeliverySettled,
                    "Receipt state changed during reconciliation. Reload the operation."));
        await MirrorScheduleAsync(updated, ct); await transaction.CommitAsync(ct);
        return updated;
    }

    public async Task<PublicationOperationModel> ConfirmAsync(
        string scheduleId,
        string operationId,
        ProviderReceipt receipt,
        string message,
        DateTimeOffset now,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockScheduleAsync(scheduleId, ct);
        var previous = await FindOperationAsync(scheduleId, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Publication operation not found."));
        // A repeated confirmation answers the operation it already settled.
        if (previous.Id == operationId && previous.Receipt?.Confirmation is { } settled
            && settled.Outcome == receipt.Confirmation?.Outcome && previous.Receipt.ExternalId == receipt.ExternalId)
            return previous;
        if (previous.Id != operationId || !previous.CanConfirm)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.DeliverySettled,
                    "This delivery is already settled or was queued again. Reload the plan."));

        var sent = receipt.Confirmation?.Outcome == ConfirmedOutcomeType.Sent;
        var updated = previous with
        {
            Status = sent ? PublicationStatus.Published : PublicationStatus.Held,
            Phase = sent ? "confirmed_sent" : "confirmed_not_sent",
            Receipt = receipt,
            Message = message,
            UpdatedAt = now
        };
        await db.PublicationOperations.Where(x => x.Id == operationId).ExecuteUpdateAsync(
            update => update
                .SetProperty(x => x.Status, updated.Status)
                .SetProperty(x => x.Json, MarketingJson.Write(updated)),
            ct);
        await MirrorScheduleAsync(updated, ct);
        await transaction.CommitAsync(ct);
        return updated;
    }

    public async Task<MetricCacheModel> GetMetricsAsync(string scheduleId, CancellationToken ct)
    {
        var latest = await LatestObservationsAsync(scheduleId, ct);
        var history = await db.MetricObservations
            .AsNoTracking()
            .Where(x => x.ScheduleId == scheduleId)
            .OrderByDescending(x => x.RecordedAt)
            .Take(MaximumHistory + 1)
            .Select(x => x.Json)
            .ToListAsync(ct);
        var attemptJson = await db.MetricReadAttempts
            .AsNoTracking()
            .Where(x => x.ScheduleId == scheduleId && x.Purpose == MetricReadType.Metrics)
            .OrderByDescending(x => x.AttemptedAt)
            .Select(x => x.Json)
            .FirstOrDefaultAsync(ct);
        return new(
            scheduleId,
            latest,
            attemptJson is null ? null : MarketingJson.Read<MetricAttemptModel>(attemptJson))
        {
            History = history.Take(MaximumHistory).Select(MarketingJson.Read<MetricObservationModel>).ToArray(),
            HistoryTruncated = history.Count > MaximumHistory
        };
    }

    /// <summary>Reads each counter's latest known value, or its latest reading when none is known.</summary>
    /// <param name="scheduleId">The post.</param>
    /// <param name="ct">Stops the read.</param>
    private async Task<MetricObservationModel[]> LatestObservationsAsync(string scheduleId, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<string>(
            $"""
             SELECT DISTINCT ON (name) json::text AS "Value"
             FROM marketing.metric_observations
             WHERE schedule_id = {scheduleId}
             ORDER BY name, (json ->> 'value') IS NULL, recorded_at DESC, id
             """).ToListAsync(ct);
        return rows.Select(MarketingJson.Read<MetricObservationModel>).ToArray();
    }

    public async Task<string> ReserveMetricReadAsync(
        string scheduleId,
        string connectionId,
        int revision,
        DateTimeOffset now,
        int maximumPerHour,
        int cooldownSeconds,
        CancellationToken ct,
        MetricReadType purpose = MetricReadType.Metrics)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (
            await db.DeliveryConnections.Where(
                x => x.Id == connectionId
                    && x.Revision == revision
                    && x.VerificationStatus == ConnectionVerificationStatus.Verified)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.Revision, revision), ct) != 1)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.ConnectionChanged,
                "Reverify the original account before reading metrics."));
        if (maximumPerHour <= 0
            || await db.MetricReadAttempts.CountAsync(
                x => x.AttemptedAt >= now.AddHours(-1).ToUnixTimeMilliseconds(),
                ct) >= maximumPerHour)
            throw new AppException(MarketingErrors.Throttled("The configured hourly metric-read budget is exhausted."));
        if (
            await db.MetricReadAttempts.AnyAsync(
                x =>
                    x.ScheduleId == scheduleId
                        && x.AttemptedAt >= now.AddSeconds(-Math.Max(1, cooldownSeconds)).ToUnixTimeMilliseconds(),
                ct))
            throw new AppException(
                MarketingErrors.Throttled(
                    "A metric refresh was requested recently. Keep the cached observations until the cooldown ends."));
        var id = Guid.NewGuid().ToString("N");
        db.MetricReadAttempts.Add(
            new()
            {
                Id = id,
                ScheduleId = scheduleId,
                Purpose = purpose,
                AttemptedAt = now.ToUnixTimeMilliseconds(),
                Json = MarketingJson.Write(
                    new MetricAttemptModel(now, "pending", "An explicit bounded provider read was requested."))
            });
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return id;
    }

    public async Task CompleteMetricReadAsync(
        string attemptId,
        MetricAttemptModel attempt,
        IReadOnlyList<MetricObservationModel> observations,
        CancellationToken ct)
    {
        var row = await db.MetricReadAttempts.SingleAsync(x => x.Id == attemptId, ct);
        if (MarketingJson.Read<MetricAttemptModel>(row.Json).Status != "pending") return;
        row.Json = MarketingJson.Write(attempt);
        foreach (var observation in observations)
            db.MetricObservations.Add(
                new() { Id = observation.Id, ScheduleId = observation.ScheduleId, Name = observation.Name,
                RecordedAt = attempt.AttemptedAt.ToUnixTimeMilliseconds(), Json = MarketingJson.Write(observation) });
        await db.SaveChangesAsync(ct);
    }
}
