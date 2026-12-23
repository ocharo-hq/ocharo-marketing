using OcharoMarketing.Application.Generations.Enums;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Domain.Generations.Enums;

namespace OcharoMarketing.Application.Generations.Repositories;

/// <summary>Accesses generation jobs with lease ownership checks.</summary>
public interface IGenerationJobRepository
{
    Task<string?> FindJobPayloadAsync(string id, CancellationToken cancellationToken);

    /// <summary>Reads a job as it stands now.</summary>
    /// <param name="id">The job.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<GenerationJobModel> GetJobAsync(string id, CancellationToken cancellationToken);

    Task EnqueueAsync(
        GenerationJobModel job,
        string payloadJson,
        JobRequester? requestedBy,
        CancellationToken cancellationToken);

    /// <summary>Claims the oldest due job of one kind, after settling that kind's expired claims.</summary>
    /// <param name="kind">The kind the caller runs.</param>
    /// <param name="now">The current time.</param>
    /// <param name="lease">How long the claim holds.</param>
    /// <param name="cancellationToken">Cancels the claim.</param>
    /// <returns>The claim; null when no job is due or another worker took it.</returns>
    Task<JobClaim?> ClaimAsync(
        GenerationJobType kind,
        DateTimeOffset now,
        TimeSpan lease,
        CancellationToken cancellationToken);

    /// <summary>Records a claimed job's step; the one before the paid call needs a claim that still holds.</summary>
    /// <param name="claim">The claim.</param>
    /// <param name="checkpoint">The step, with what the provider answered so far.</param>
    /// <param name="now">The current time.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task CheckpointAsync(
        JobClaim claim,
        GenerationCheckpointModel checkpoint,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Finds how far a claimed paid job got; null for a card.</summary>
    /// <param name="claim">The claim.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<GenerationProgressStatus?> FindProgressAsync(JobClaim claim, CancellationToken cancellationToken);

    Task CompleteAsync(JobClaim claim, string[] outputIds, CancellationToken cancellationToken);
    Task FailAsync(JobClaim claim, string message, bool uncertain, CancellationToken cancellationToken);

    /// <summary>Gives a claim up: the job runs again, or is unknown when its call may have been made.</summary>
    /// <param name="claim">The claim.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task ReleaseAsync(JobClaim claim, CancellationToken cancellationToken);

    /// <summary>Returns a claimed job to the queue, due at a later time.</summary>
    /// <param name="claim">The claim.</param>
    /// <param name="message">What the job waits for.</param>
    /// <param name="dueAt">The earliest time of the next claim.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task RetryLaterAsync(
        JobClaim claim,
        string message,
        DateTimeOffset dueAt,
        CancellationToken cancellationToken);
}
