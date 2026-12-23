using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Deliveries.Enums;

namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Represents an earlier operation of a plan, replaced by a newer queue action.</summary>
/// <param name="OperationId">The earlier operation.</param>
/// <param name="Status">Where it ended.</param>
/// <param name="AuthorizedAt">When it was queued.</param>
/// <param name="UpdatedAt">When it ended.</param>
/// <param name="Message">Why it ended there.</param>
/// <param name="Receipt">Its last receipt, with the operator's confirmation.</param>
public sealed record PublicationAttemptModel(
    string OperationId,
    PublicationStatus Status,
    DateTimeOffset AuthorizedAt,
    DateTimeOffset UpdatedAt,
    string? Message,
    ProviderReceipt? Receipt);
