namespace OcharoMarketing.Domain.Posts.Enums;

/// <summary>Refers to where a plan stands between the calendar and the channel.</summary>
public enum ScheduleStatus
{
    /// <summary>Refers to a plan nobody has authorized for delivery.</summary>
    Planned,

    /// <summary>Refers to a plan authorized for delivery at its time.</summary>
    Queued,

    /// <summary>Refers to a plan a worker is delivering.</summary>
    Running,

    /// <summary>Refers to a plan whose post the provider confirmed.</summary>
    Published,

    /// <summary>Refers to a plan the provider refused.</summary>
    Failed,

    /// <summary>Refers to a plan whose delivery outcome nobody can prove yet.</summary>
    Unknown,

    /// <summary>Refers to a plan withdrawn before delivery.</summary>
    Cancelled,
}
