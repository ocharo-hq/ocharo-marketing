using OcharoMarketing.Domain.Generations.Enums;

namespace OcharoMarketing.Application.Generations.Models;

/// <summary>Represents a job one worker run holds, by its claim token.</summary>
public sealed record JobClaim(
    string Id,
    GenerationJobType Kind,
    string PayloadJson,
    string ClaimToken,
    int Attempt)
{
    /// <summary>Gets who asked for the job; null for a job from before they were recorded.</summary>
    public JobRequester? RequestedBy { get; init; }

    /// <summary>Gets when the job was asked for.</summary>
    public DateTimeOffset AcceptedAt { get; init; }

    /// <summary>Gets the last durable step of a paid job; null for a card.</summary>
    public GenerationCheckpointModel? Checkpoint { get; init; }
}
