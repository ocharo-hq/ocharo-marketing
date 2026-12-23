using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Generations;
using OcharoMarketing.Application.Generations.Enums;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Domain.Generations.Entities;
using OcharoMarketing.Domain.Generations.Enums;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Persistence.Generations.Repositories;

/// <summary>Accesses generation jobs with lease ownership checks.</summary>
public sealed class GenerationJobRepository(OcharoMarketingDbContext db) : IGenerationJobRepository
{
    private const string UnknownMessage =
        "The run was interrupted after the request was sent. Inspect the provider before retrying.";

    private const string InterruptedMessage = "The run was interrupted before it finished. It runs again.";
    private const string StoreMessage = "The image is ready; saving it is tried again.";
    private const string ExhaustedMessage = "The run was interrupted too many times. Queue it again.";

    private const string StoreExhaustedMessage =
        "The image was generated but could not be saved. It is kept on the server.";

    public Task<string?> FindJobPayloadAsync(string id, CancellationToken ct) =>
        db.GenerationJobs.AsNoTracking().Where(x => x.Id == id).Select(x => x.PayloadJson).SingleOrDefaultAsync(ct);

    public async Task<GenerationJobModel> GetJobAsync(string id, CancellationToken ct) =>
        MarketingJson.Read<GenerationJobModel>(await db.GenerationJobs.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.Json)
            .SingleAsync(ct));

    public async Task EnqueueAsync(
        GenerationJobModel job,
        string payloadJson,
        JobRequester? requestedBy,
        CancellationToken ct)
    {
        db.GenerationJobs.Add(new GenerationJobRecord { Id = job.Id, Kind = job.Kind, Status = job.Status,
            CreatedAt = job.CreatedAt.ToUnixTimeMilliseconds(),
            Json = MarketingJson.Write(job),
            PayloadJson = payloadJson,
            RequestedBySubject = requestedBy?.Subject, RequestedInOrganization = requestedBy?.OrganizationId });
        await db.SaveChangesAsync(ct);
    }

    public async Task<JobClaim?> ClaimAsync(
        GenerationJobType kind,
        DateTimeOffset now,
        TimeSpan lease,
        CancellationToken ct)
    {
        var timestamp = now.ToUnixTimeMilliseconds();
        await SettleExpiredAsync(kind, timestamp, ct);

        // A queued job with a lease time waits until then: its images are ready and storing them failed.
        var candidate = await db.GenerationJobs
            .AsNoTracking()
            .Where(x => x.Kind == kind && x.Status == GenerationJobStatus.Queued
                && (x.LeaseExpiresAt == null || x.LeaseExpiresAt <= timestamp))
            .OrderBy(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id,
                x.Json,
                x.CheckpointJson,
                x.CreatedAt,
                x.Attempts,
                x.RequestedBySubject,
                x.RequestedInOrganization,
            })
            .FirstOrDefaultAsync(ct);
        if (candidate is null) return null;

        var token = Guid.NewGuid().ToString("N");
        var expiry = now.Add(lease).ToUnixTimeMilliseconds();
        var checkpoint = ReadCheckpoint(candidate.CheckpointJson);
        if (kind == GenerationJobType.Image && checkpoint?.Progress != GenerationProgressStatus.Generated)
            checkpoint = new GenerationCheckpointModel(GenerationProgressStatus.Claimed);
        var checkpointJson = checkpoint is null ? null : MarketingJson.Write(checkpoint);
        var runningJson = MarketingJson.Write(MarketingJson.Read<GenerationJobModel>(candidate.Json) with
        {
            Status = GenerationJobStatus.Running,
            Message = null,
        });
        // Every claim adds an attempt, so an equal count proves the checkpoint read above is still the stored one.
        var changed = await db.GenerationJobs
            .Where(x => x.Id == candidate.Id
                && x.Status == GenerationJobStatus.Queued
                && x.Attempts == candidate.Attempts)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(x => x.Status, GenerationJobStatus.Running)
                    .SetProperty(x => x.ClaimToken, token)
                    .SetProperty(x => x.LeaseExpiresAt, (long?)expiry)
                    .SetProperty(x => x.Attempts, x => x.Attempts + 1)
                    .SetProperty(x => x.CheckpointJson, checkpointJson)
                    .SetProperty(x => x.Json, runningJson),
                ct);
        if (changed != 1) return null;

        var payload = await FindJobPayloadAsync(candidate.Id, ct);
        return new JobClaim(candidate.Id, kind, payload!, token, candidate.Attempts + 1)
        {
            RequestedBy = candidate.RequestedBySubject is { } subject
                && candidate.RequestedInOrganization is { } organization
                ? new(subject, organization)
                : null,
            AcceptedAt = DateTimeOffset.FromUnixTimeMilliseconds(candidate.CreatedAt),
            Checkpoint = checkpoint,
        };
    }

    public async Task CheckpointAsync(
        JobClaim claim,
        GenerationCheckpointModel checkpoint,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var checkpointJson = MarketingJson.Write(checkpoint);
        var timestamp = now.ToUnixTimeMilliseconds();
        // Once the lease is over another worker may take the job, so no paid call may begin under it.
        var needsLease = checkpoint is { Progress: GenerationProgressStatus.Dispatched, Receipt: null };
        var changed = await db.GenerationJobs.Where(Owned(claim))
            .Where(x => !needsLease || x.LeaseExpiresAt > timestamp)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.CheckpointJson, checkpointJson), ct);
        if (changed != 1)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ClaimLost,
                    "The worker lost ownership before its checkpoint was saved."));
    }

    public async Task<GenerationProgressStatus?> FindProgressAsync(JobClaim claim, CancellationToken ct) =>
        ReadCheckpoint(await db.GenerationJobs.AsNoTracking()
            .Where(x => x.Id == claim.Id)
            .Select(x => x.CheckpointJson)
            .SingleAsync(ct))?.Progress;

    public async Task CompleteAsync(JobClaim claim, string[] outputIds, CancellationToken ct) =>
        await FinishAsync(claim, GenerationJobStatus.Completed, outputIds, null, null, ct);

    public async Task FailAsync(JobClaim claim, string message, bool uncertain, CancellationToken ct) =>
        await FinishAsync(
            claim,
            uncertain ? GenerationJobStatus.Unknown : GenerationJobStatus.Failed,
            [],
            message,
            null,
            ct);

    public async Task ReleaseAsync(JobClaim claim, CancellationToken ct)
    {
        var (status, message) = AfterInterruption(claim.Kind, await FindProgressAsync(claim, ct), isExhausted: false);
        await FinishAsync(claim, status, [], message, null, ct);
    }

    public async Task RetryLaterAsync(JobClaim claim, string message, DateTimeOffset dueAt, CancellationToken ct) =>
        await FinishAsync(
            claim,
            GenerationJobStatus.Queued,
            [],
            message,
            dueAt.ToUnixTimeMilliseconds(),
            ct);

    /// <summary>Settles the kind's claims whose worker stopped without an answer.</summary>
    private async Task SettleExpiredAsync(GenerationJobType kind, long timestamp, CancellationToken ct)
    {
        var expired = await db.GenerationJobs.AsNoTracking()
            .Where(x => x.Kind == kind
                && x.Status == GenerationJobStatus.Running
                && x.LeaseExpiresAt <= timestamp)
            .Select(x => new { x.Id, x.Json, x.CheckpointJson, x.ClaimToken, x.Attempts })
            .ToListAsync(ct);
        foreach (var row in expired)
        {
            var progress = ReadCheckpoint(row.CheckpointJson)?.Progress;
            var (status, message) = AfterInterruption(
                kind,
                progress,
                !GenerationRecoveryRules.HasAttemptsLeft(progress, row.Attempts));
            await WriteOutcomeAsync(
                x => x.Id == row.Id
                    && x.Status == GenerationJobStatus.Running
                    && x.ClaimToken == row.ClaimToken
                    && x.CheckpointJson == row.CheckpointJson
                    && x.LeaseExpiresAt <= timestamp,
                MarketingJson.Read<GenerationJobModel>(row.Json) with { Status = status, Message = message },
                null,
                ct);
        }
    }

    /// <summary>Decides what a job whose run ended without an answer becomes, and why.</summary>
    private static (GenerationJobStatus Status, string Message) AfterInterruption(
        GenerationJobType kind,
        GenerationProgressStatus? progress,
        bool isExhausted)
    {
        if (!GenerationRecoveryRules.CanRunAgain(kind, progress))
            return (GenerationJobStatus.Unknown, UnknownMessage);

        var isGenerated = progress == GenerationProgressStatus.Generated;
        if (isExhausted)
            return isGenerated
                ? (GenerationJobStatus.Unknown, StoreExhaustedMessage)
                : (GenerationJobStatus.Failed, ExhaustedMessage);

        return (GenerationJobStatus.Queued, isGenerated ? StoreMessage : InterruptedMessage);
    }

    private async Task FinishAsync(
        JobClaim claim,
        GenerationJobStatus status,
        string[] outputs,
        string? message,
        long? dueAt,
        CancellationToken ct)
    {
        var json = await db.GenerationJobs.AsNoTracking()
            .Where(x => x.Id == claim.Id)
            .Select(x => x.Json)
            .SingleAsync(ct);
        var model = MarketingJson.Read<GenerationJobModel>(json) with
        {
            Status = status,
            OutputAssetIds = outputs,
            Message = message,
        };
        if (await WriteOutcomeAsync(Owned(claim), model, dueAt, ct) != 1)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.ClaimLost,
                "This worker no longer owns the job lease."));
    }

    /// <summary>Writes an outcome and ends the claim, and returns the rows it reached.</summary>
    private Task<int> WriteOutcomeAsync(
        Expression<Func<GenerationJobRecord, bool>> guard,
        GenerationJobModel model,
        long? dueAt,
        CancellationToken ct)
    {
        var json = MarketingJson.Write(model);
        return db.GenerationJobs.Where(guard).ExecuteUpdateAsync(
            update => update
                .SetProperty(x => x.Status, model.Status)
                .SetProperty(x => x.Json, json)
                .SetProperty(x => x.ClaimToken, (string?)null)
                .SetProperty(x => x.LeaseExpiresAt, dueAt),
            ct);
    }

    private static Expression<Func<GenerationJobRecord, bool>> Owned(JobClaim claim) =>
        x => x.Id == claim.Id && x.Status == GenerationJobStatus.Running && x.ClaimToken == claim.ClaimToken;

    private static GenerationCheckpointModel? ReadCheckpoint(string? json) =>
        json is null ? null : MarketingJson.Read<GenerationCheckpointModel>(json);
}
