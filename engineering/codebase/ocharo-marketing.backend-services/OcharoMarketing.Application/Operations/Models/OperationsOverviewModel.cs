using System.Text.Json.Serialization;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Posts.Models;

namespace OcharoMarketing.Application.Operations.Models;

/// <summary>Read-only monitoring over local receipts, worker health and manual evidence.</summary>
public sealed record OperationsOverviewModel(
    DateTimeOffset ObservedAt,
    DateTimeOffset WeekStartsAt,
    DateTimeOffset WeekEndsAt,
    string TimeZone, ChannelSummaryModel[] Channels, WorkerHealthModel[] Workers, AutomationRunModel Automation,
    DeliverySettingsModel Delivery, int ApprovedUnplanned, int Queued, int Running, int Failed, int Unknown, int Held,
    ScheduleModel[] AttentionPlans, PublicationOperationModel[] AttentionDeliveries,
    EngagementObservationModel[] Observations, MetricObservationModel[] ProviderObservations, int ObservationCount);
