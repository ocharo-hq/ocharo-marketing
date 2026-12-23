using OcharoMarketing.Domain.Deliveries.Enums;

namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Represents a channel connection as the desk reads it, its setup and verification included.</summary>
public sealed record ConnectionModel(
    string Id,
    string Name,
    string Kind,
    string Status,
    string[] Capabilities,
    string SetupHint,
    string DocumentationUrl,
    int ConnectionRevision = 0,
    ConnectionVerificationStatus VerificationStatus = ConnectionVerificationStatus.NotVerified,
    bool ExecutionEnabled = false,
    bool MetricReadsEnabled = false,
    string? AccountId = null,
    string? DestinationId = null,
    string? DisplayName = null,
    DateTimeOffset? VerifiedAt = null,
    string? SafeMessage = null,
    bool CanVerify = false,
    int HeldCount = 0);
