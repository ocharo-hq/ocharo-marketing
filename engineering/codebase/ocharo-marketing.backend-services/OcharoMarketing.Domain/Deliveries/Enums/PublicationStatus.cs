namespace OcharoMarketing.Domain.Deliveries.Enums;

/// <summary>Refers to where a publication operation stands in its lifecycle.</summary>
public enum PublicationStatus
{
    /// <summary>Refers to an operation waiting for its time.</summary>
    Queued,

    /// <summary>Refers to an operation a worker holds.</summary>
    Running,

    /// <summary>Refers to an operation whose authorization no longer stands.</summary>
    Held,

    /// <summary>Refers to an operation the provider confirmed.</summary>
    Published,

    /// <summary>Refers to an operation the provider refused.</summary>
    Failed,

    /// <summary>Refers to an operation whose outcome nobody can prove yet.</summary>
    Unknown,

    /// <summary>Refers to an operation withdrawn before dispatch.</summary>
    Cancelled,
}
