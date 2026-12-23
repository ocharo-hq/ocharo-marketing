namespace OcharoMarketing.Api.Deliveries.Models;

/// <summary>Represents the plan a person cancels, as they saw it.</summary>
public sealed record CancelScheduleInput
{
    /// <summary>Gets the time the person saw; a plan that stands elsewhere is refused.</summary>
    public required DateTimeOffset ExpectedScheduledAt { get; init; }
}
