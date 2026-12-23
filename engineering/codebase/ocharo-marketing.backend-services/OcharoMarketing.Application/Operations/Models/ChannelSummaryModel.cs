using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Operations.Models;

/// <summary>Combines strategy with evidence without treating planned or accepted posts as published.</summary>
public sealed record ChannelSummaryModel(ChannelStrategyModel Strategy, int WeeklySlots, int UpcomingPlans,
    int ConfirmedReceiptsThisWeek,
    int ManualPostsThisWeek,
    int DuePlans,
    DateTimeOffset? LastObservationAt,
    string[] Warnings);
