namespace OcharoMarketing.Domain.Scanning.Enums;

/// <summary>Refers to where a source image analysis stands.</summary>
public enum SourceAnalysisStatus
{
    /// <summary>Refers to an analysis whose provider call has no recorded answer.</summary>
    Pending,

    /// <summary>Refers to an analysis whose provider is off or not configured.</summary>
    Unavailable,

    /// <summary>Refers to an analysis that produced no usable text.</summary>
    Failed,

    /// <summary>Refers to an analysis cut off before its answer was recorded.</summary>
    Unknown,

    /// <summary>Refers to an analysis whose suggested text waits for review.</summary>
    Ready,

    /// <summary>Refers to an analysis whose text a person reviewed.</summary>
    Reviewed,
}
