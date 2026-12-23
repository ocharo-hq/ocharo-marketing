namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Holds what this run may deliver, and within which limit.</summary>
/// <param name="PublishingEnabled">Whether queued posts go out.</param>
/// <param name="MetricReadsEnabled">Whether paid metric reads run.</param>
/// <param name="AccountVerificationEnabled">Whether an account may be verified.</param>
/// <param name="MaximumLatenessMinutes">The most minutes after its time a post may still go out.</param>
public sealed record DeliverySettingsModel(
    bool PublishingEnabled,
    bool MetricReadsEnabled,
    bool AccountVerificationEnabled,
    int MaximumLatenessMinutes);
