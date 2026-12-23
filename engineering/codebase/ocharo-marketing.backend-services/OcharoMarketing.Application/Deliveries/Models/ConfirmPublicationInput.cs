using System.Text.Json.Serialization;
using OcharoMarketing.Application.Providers.Enums;

namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Represents an operator's word on a delivery whose outcome is unknown.</summary>
/// <param name="OperationId">The operation the operator checked.</param>
/// <param name="Outcome">What the provider's history shows.</param>
/// <param name="Post">The post's address or id; needed for a sent post.</param>
public sealed record ConfirmPublicationInput(
    string OperationId,
    [property: JsonRequired] ConfirmedOutcomeType Outcome,
    string? Post = null);
