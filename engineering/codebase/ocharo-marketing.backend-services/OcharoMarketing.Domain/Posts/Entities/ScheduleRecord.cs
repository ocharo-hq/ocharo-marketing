using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Posts.Enums;

namespace OcharoMarketing.Domain.Posts.Entities;

/// <summary>Stores a plan: one approved draft revision, its channel and its time.</summary>
public sealed class ScheduleRecord
{
    /// <summary>Gets or sets the plan's id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the id of the planned draft.</summary>
    public string DraftId { get; set; } = string.Empty;

    /// <summary>Gets or sets the approved revision the plan posts.</summary>
    public int DraftRevision { get; set; } = 1;

    /// <summary>Gets or sets the channel the plan posts to.</summary>
    public ChannelType Channel { get; set; }

    /// <summary>Gets or sets when the plan is due, in Unix milliseconds.</summary>
    public long ScheduledAt { get; set; } = 0;

    /// <summary>Gets or sets the plan's status.</summary>
    public ScheduleStatus Status { get; set; }

    /// <summary>Gets or sets the plan as the desk reads it.</summary>
    public string Json { get; set; } = string.Empty;
}
