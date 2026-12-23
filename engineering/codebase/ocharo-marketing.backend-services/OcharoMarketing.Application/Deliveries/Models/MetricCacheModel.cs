namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Holds a publication's latest metrics, their history and the last read.</summary>
public sealed record MetricCacheModel(
    string ScheduleId,
    MetricObservationModel[] Observations,
    MetricAttemptModel? LastAttempt)
{
    public MetricObservationModel[] History { get; init; } = [];
    public bool HistoryTruncated { get; init; }
}
