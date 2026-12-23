namespace OcharoMarketing.Application.Providers;

/// <summary>Reports provider acceptance separately from delivery and engagement.</summary>
/// <param name="Outcome">The evidence the provider gave.</param>
/// <param name="Provider">The provider's key.</param>
/// <param name="Code">The outcome's machine code.</param>
/// <param name="Message">The outcome in words an operator reads.</param>
/// <param name="Receipt">The last completed stage.</param>
/// <param name="RetryAfter">The wait the provider asked for before the same call.</param>
public sealed record SocialPublishResult(
    BrokerOutcome Outcome,
    string Provider,
    string Code,
    string Message,
    ProviderReceipt? Receipt = null,
    TimeSpan? RetryAfter = null);
