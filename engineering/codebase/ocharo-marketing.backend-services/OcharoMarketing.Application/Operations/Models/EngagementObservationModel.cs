using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Operations.Models;

/// <summary>Records who entered a manual observation without pretending the provider verified it.</summary>
public sealed record EngagementObservationModel(
    EngagementInput Observation,
    DateTimeOffset RecordedAt,
    string RecordedBy,
    string Source = "manual")
{
    public decimal? EngagementRate =>
        Observation.Reach is > 0 && Observation.Likes.HasValue && Observation.Comments.HasValue
        && Observation.Shares.HasValue && Observation.Saves.HasValue
        ? decimal.Round(
            (
                Observation.Likes.Value + (
                    decimal)Observation.Comments.Value + Observation.Shares.Value + Observation.Saves.Value)
            / Observation.Reach.Value * 100, 2) : null;
}
