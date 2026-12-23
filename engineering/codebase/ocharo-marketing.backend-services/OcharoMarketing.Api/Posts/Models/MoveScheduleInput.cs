namespace OcharoMarketing.Api.Posts.Models;

/// <summary>Represents the new time of a plan.</summary>
public sealed record MoveScheduleInput
{
    /// <summary>Gets the time the person saw; a plan that stands elsewhere is refused.</summary>
    public required DateTimeOffset ExpectedScheduledAt { get; init; }

    /// <summary>Gets the new time.</summary>
    public required DateTimeOffset ScheduledAt { get; init; }
}
