using OcharoMarketing.Domain.Generations.Enums;

namespace OcharoMarketing.Domain.Generations.Entities;

/// <summary>Stores a job of the generation worker: a card or an image.</summary>
public sealed class GenerationJobRecord
{
    /// <summary>Gets or sets the durable provider checkpoint.</summary>
    public string? CheckpointJson { get; set; }

    /// <summary>Gets or sets the job's id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets what the job makes.</summary>
    public GenerationJobType Kind { get; set; }

    /// <summary>Gets or sets the job's status.</summary>
    public GenerationJobStatus Status { get; set; }

    /// <summary>Gets or sets the input the job was asked with.</summary>
    public string PayloadJson { get; set; } = string.Empty;

    /// <summary>Gets or sets the job as the desk reads it.</summary>
    public string Json { get; set; } = string.Empty;

    /// <summary>Gets or sets when the job was asked for, in Unix milliseconds.</summary>
    public long CreatedAt { get; set; } = 0;

    /// <summary>Gets or sets when the worker's lease ends, in Unix milliseconds; null without one.</summary>
    public long? LeaseExpiresAt { get; set; } = null;

    /// <summary>Gets or sets the token of the worker run that holds the job; null without one.</summary>
    public string? ClaimToken { get; set; } = null;

    /// <summary>Gets or sets how often a worker took the job.</summary>
    public int Attempts { get; set; } = 0;

    /// <summary>Gets or sets the <c>sub</c> of the person who asked; null for a job from before it was kept.</summary>
    public string? RequestedBySubject { get; set; }

    /// <summary>Gets or sets the organization that person asked in.</summary>
    public string? RequestedInOrganization { get; set; }
}
