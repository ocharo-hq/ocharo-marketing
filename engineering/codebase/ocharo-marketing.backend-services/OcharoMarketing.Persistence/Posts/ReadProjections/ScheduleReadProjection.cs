namespace OcharoMarketing.Persistence.Posts.ReadProjections;

/// <summary>Represents a plan's document with its columns and the title of the revision it froze.</summary>
internal sealed record ScheduleReadProjection
{
    /// <summary>Gets the plan's id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the draft the plan was made from.</summary>
    public required string DraftId { get; init; }

    /// <summary>Gets the channel.</summary>
    public required string Channel { get; init; }

    /// <summary>Gets the status.</summary>
    public required string Status { get; init; }

    /// <summary>Gets the time.</summary>
    public required DateTimeOffset ScheduledAt { get; init; }

    /// <summary>Gets the plan's document.</summary>
    public required string Json { get; init; }

    /// <summary>Gets the title the plan shows; none when neither the plan nor its revision holds one.</summary>
    public string? DraftTitle { get; init; }
}
