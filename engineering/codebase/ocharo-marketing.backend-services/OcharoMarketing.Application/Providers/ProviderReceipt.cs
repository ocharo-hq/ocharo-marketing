namespace OcharoMarketing.Application.Providers;

/// <summary>Identifies a completed provider stage for durable reconciliation.</summary>
/// <param name="Provider">The provider's key.</param>
/// <param name="Stage">The last completed stage.</param>
/// <param name="ExternalId">The provider's id for what the stage made.</param>
/// <param name="RelatedIds">The accounts, channels and uploads the stage belongs to.</param>
/// <param name="Confirmation">The operator's word on the outcome; none when the provider proved it.</param>
public sealed record ProviderReceipt(
    string Provider,
    string Stage,
    string ExternalId,
    IReadOnlyDictionary<string, string>? RelatedIds = null,
    ReceiptConfirmation? Confirmation = null);
