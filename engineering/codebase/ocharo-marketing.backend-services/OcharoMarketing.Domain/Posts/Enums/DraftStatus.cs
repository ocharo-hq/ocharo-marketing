namespace OcharoMarketing.Domain.Posts.Enums;

/// <summary>Refers to where a draft's current revision stands in review.</summary>
public enum DraftStatus
{
    /// <summary>Refers to a revision nobody has approved.</summary>
    Draft,

    /// <summary>Refers to a revision approved for scheduling.</summary>
    Approved,
}
