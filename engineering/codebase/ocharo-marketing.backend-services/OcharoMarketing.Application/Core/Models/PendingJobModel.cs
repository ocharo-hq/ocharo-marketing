using OcharoMarketing.Domain.Generations.Enums;

namespace OcharoMarketing.Application.Core.Models;

/// <summary>Represents a generation job that has not finished.</summary>
public sealed record PendingJobModel
{
    /// <summary>Gets the job's id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets what the job makes.</summary>
    public required GenerationJobType Kind { get; init; }

    /// <summary>Gets whether the job waits or runs.</summary>
    public required GenerationJobStatus Status { get; init; }

    /// <summary>Gets when the job was asked for.</summary>
    public required DateTimeOffset CreatedAt { get; init; }
}
