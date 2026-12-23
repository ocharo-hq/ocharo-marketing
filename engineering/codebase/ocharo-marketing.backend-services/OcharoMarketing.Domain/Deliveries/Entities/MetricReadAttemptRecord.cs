using OcharoMarketing.Domain.Deliveries.Enums;

namespace OcharoMarketing.Domain.Deliveries.Entities;

/// <summary>Persists delivery evidence independently of provider secrets.</summary>
public sealed class MetricReadAttemptRecord
{
    public string Id { get; set; } = "";
    public MetricReadType Purpose { get; set; }
    public string ScheduleId { get; set; } = "";
    public long AttemptedAt { get; set; }
    public string Json { get; set; } = "";
}
