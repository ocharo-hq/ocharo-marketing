using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Posts.Enums;

namespace OcharoMarketing.Application.Posts.Models;

/// <summary>Represents which plans a list holds.</summary>
public sealed record ScheduleFilterModel
{
    /// <summary>Gets the first instant of the range; none leaves it open.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Gets the instant the range ends before; none leaves it open.</summary>
    public DateTimeOffset? To { get; init; }

    /// <summary>Gets the status; none keeps all.</summary>
    public ScheduleStatus? Status { get; init; }

    /// <summary>Gets the channel; none keeps all.</summary>
    public ChannelType? Channel { get; init; }

    /// <summary>Gets the draft the plans were made from; none keeps all.</summary>
    public string? DraftId { get; init; }
}
