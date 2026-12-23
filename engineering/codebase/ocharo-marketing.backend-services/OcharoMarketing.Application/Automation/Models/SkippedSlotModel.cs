using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>Represents one post a fill planned nowhere on a channel.</summary>
public sealed record SkippedSlotModel
{
    /// <summary>Gets the post.</summary>
    public required string DraftId { get; init; }

    /// <summary>Gets the channel.</summary>
    public required ChannelType Channel { get; init; }

    /// <summary>Gets why, as people read it.</summary>
    public required string Reason { get; init; }
}
