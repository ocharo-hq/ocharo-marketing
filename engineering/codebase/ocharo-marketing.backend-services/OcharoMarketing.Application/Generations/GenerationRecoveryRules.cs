using OcharoMarketing.Application.Generations.Enums;
using OcharoMarketing.Domain.Generations.Enums;

namespace OcharoMarketing.Application.Generations;

/// <summary>Holds when an interrupted job may run again without repeating a paid call.</summary>
public static class GenerationRecoveryRules
{
    /// <summary>The most claims a job gets when each one ends without an answer.</summary>
    public const int MaximumInterruptedAttempts = 3;

    /// <summary>The most claims a job gets to store images it already paid for.</summary>
    public const int MaximumStoreAttempts = 12;

    /// <summary>Tells whether an interrupted job can run again: nothing was sent, or its images are kept.</summary>
    /// <param name="kind">What the job makes.</param>
    /// <param name="progress">The job's last durable step; none on a job an earlier release ran.</param>
    public static bool CanRunAgain(GenerationJobType kind, GenerationProgressStatus? progress) =>
        kind == GenerationJobType.Card
        || progress is GenerationProgressStatus.Claimed or GenerationProgressStatus.Generated;

    /// <summary>Tells whether a job has claims left after one that ended without an answer.</summary>
    /// <param name="progress">The job's last durable step.</param>
    /// <param name="attempts">The claims it had.</param>
    public static bool HasAttemptsLeft(GenerationProgressStatus? progress, int attempts) =>
        attempts < (progress == GenerationProgressStatus.Generated ? MaximumStoreAttempts : MaximumInterruptedAttempts);
}
