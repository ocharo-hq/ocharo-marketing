namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Records the last try to read a publication's metrics.</summary>
public sealed record MetricAttemptModel(DateTimeOffset AttemptedAt, string Status, string Message);
