namespace OcharoMarketing.Application.Generations.Enums;

/// <summary>Refers to how far a claimed paid job got.</summary>
public enum GenerationProgressStatus
{
    /// <summary>Refers to a job whose provider call has not been made.</summary>
    Claimed,

    /// <summary>Refers to a job whose provider call may have been made.</summary>
    Dispatched,

    /// <summary>Refers to a job whose images are kept on this host, not yet stored as assets.</summary>
    Generated,
}
