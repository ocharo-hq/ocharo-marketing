namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Records one metric of a publication, as its provider answered it.</summary>
public sealed record MetricObservationModel(
    string Id,
    string ScheduleId,
    string ConnectionId,
    string Provider,
    string ReceiptId,
    string Name, decimal? Value, string Availability, DateTimeOffset? ObservedAt, string? Reason,
    string Scope = "post", string Aggregation = "cumulative");
