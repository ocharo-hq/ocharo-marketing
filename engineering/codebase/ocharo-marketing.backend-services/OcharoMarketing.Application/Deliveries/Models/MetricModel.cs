namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Represents one metric the desk shows, or why it is not available.</summary>
public sealed record MetricModel(
    string Channel,
    string Name,
    decimal? Value,
    string Status,
    DateTimeOffset? ObservedAt,
    string Explanation,
    string? ScheduleId = null,
    string? ReceiptId = null,
    string? Scope = null,
    string? Aggregation = null);
