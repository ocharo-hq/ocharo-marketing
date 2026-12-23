namespace OcharoMarketing.Application.Automation.Models;

/// <summary>Represents what one fill did, by ids: a stored outcome keeps no post's words.</summary>
public sealed record SlotFillOutcomeModel
{
    /// <summary>Gets the ids of the new plans.</summary>
    public required string[] PlannedIds { get; init; }

    /// <summary>Gets the posts left without a slot.</summary>
    public required SkippedSlotModel[] Skipped { get; init; }
}
