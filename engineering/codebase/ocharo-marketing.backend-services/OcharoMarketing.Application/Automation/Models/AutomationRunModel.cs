using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>Last unattended automation passes (kept apart from settings so saving settings never erases it).</summary>
public sealed record AutomationRunModel(
    DateTimeOffset? LastSyncAt,
    CatalogueSyncReport? LastSync,
    DateTimeOffset? LastFillAt,
    int LastFillPlanned,
    string? LastError,
    DateTimeOffset? LastErrorAt)
{
    /// <summary>Gets the record before the first pass.</summary>
    public static AutomationRunModel None { get; } = new(null, null, null, 0, null, null);

    /// <summary>Gets the new catalogue products still waiting for their draft.</summary>
    public string[] PendingDraftProductIds { get; init; } = [];
}
