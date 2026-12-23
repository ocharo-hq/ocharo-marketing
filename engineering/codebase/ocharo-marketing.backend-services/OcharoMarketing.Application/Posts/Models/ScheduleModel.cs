using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Posts.Enums;

namespace OcharoMarketing.Application.Posts.Models;

/// <summary>Represents a plan as the desk reads it.</summary>
public sealed record ScheduleModel(
    string Id,
    string DraftId,
    int DraftRevision,
    ChannelType Channel,
    DateTimeOffset ScheduledAt,
    ScheduleStatus Status,
    string? Message,
    string? ExternalId,
    string? DraftTitle = null)
{
    /// <summary>Gets the limits of its channel the post breaks; only the answer to scheduling carries them.</summary>
    /// <remarks>Never stored: a limit is the channel's, not the plan's.</remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ChannelBreachModel>? LimitBreaches { get; init; }
}
