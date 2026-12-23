using OcharoMarketing.Application.Providers.Enums;

namespace OcharoMarketing.Application.Providers;

/// <summary>Represents an operator's word on a delivery whose outcome the provider could not prove.</summary>
/// <param name="Outcome">What the operator found in the provider's history.</param>
/// <param name="ConfirmedBy">The operator's Identity subject.</param>
/// <param name="ConfirmedAt">When the operator confirmed it.</param>
/// <param name="PostUrl">The post's address; none when the operator gave its id or found no post.</param>
public sealed record ReceiptConfirmation(
    ConfirmedOutcomeType Outcome,
    string ConfirmedBy,
    DateTimeOffset ConfirmedAt,
    string? PostUrl = null);
