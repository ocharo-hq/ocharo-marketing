namespace OcharoMarketing.Application.Core.Models;

/// <summary>Tells how far back the workspace's cut lists are complete; an older row may be missing.</summary>
public sealed record WorkspaceCoverageModel
{
    /// <summary>Gets the instant every open draft saved after it is listed; null when all are.</summary>
    public required DateTimeOffset? DraftsUpdatedAfter { get; init; }

    /// <summary>Gets the instant every plan due after it is listed; null when all are.</summary>
    public required DateTimeOffset? SchedulesAfter { get; init; }
}
