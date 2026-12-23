using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Operations.Models;

/// <summary>Represents what one channel did this week and what waits on it.</summary>
public sealed record ChannelCountsModel
{
    /// <summary>Gets the channel.</summary>
    public required ChannelType Channel { get; init; }

    /// <summary>Gets the plans of the next seven days, authorized or not.</summary>
    public int UpcomingPlans { get; init; }

    /// <summary>Gets the plans past their time that nobody queued.</summary>
    public int DuePlans { get; init; }

    /// <summary>Gets the posts the provider confirmed this week.</summary>
    public int ConfirmedReceipts { get; init; }

    /// <summary>Gets the posts of this week a person recorded, beside the confirmed ones.</summary>
    public int ManualPosts { get; init; }

    /// <summary>Gets when engagement was last observed, by the provider or a person; none while it never was.</summary>
    public DateTimeOffset? LastObservedAt { get; init; }
}
