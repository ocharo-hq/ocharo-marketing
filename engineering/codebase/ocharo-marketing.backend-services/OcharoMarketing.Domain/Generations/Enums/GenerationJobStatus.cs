namespace OcharoMarketing.Domain.Generations.Enums;

/// <summary>Refers to where a generation job stands in its lifecycle.</summary>
public enum GenerationJobStatus
{
    /// <summary>Refers to a job waiting for a worker.</summary>
    Queued,

    /// <summary>Refers to a job a worker holds.</summary>
    Running,

    /// <summary>Refers to a job whose outputs are stored.</summary>
    Completed,

    /// <summary>Refers to a job that made nothing.</summary>
    Failed,

    /// <summary>Refers to a job the provider may have run without a stored output.</summary>
    Unknown,
}
