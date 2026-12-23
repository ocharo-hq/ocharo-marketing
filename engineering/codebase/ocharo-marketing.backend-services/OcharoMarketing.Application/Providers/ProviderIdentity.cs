namespace OcharoMarketing.Application.Providers;

/// <summary>Carries the safe identity a provider read proved, never credentials.</summary>
/// <param name="AccountId">The provider's numeric id of the account.</param>
/// <param name="DestinationId">The numeric id of the channel or profile the account posts to.</param>
/// <param name="DisplayName">The name an operator reads.</param>
/// <param name="Capabilities">What the account may publish and read.</param>
/// <param name="VerifiedAt">When the provider answered.</param>
/// <param name="Username">The destination's public name, without an at sign; none for a private channel.</param>
public sealed record ProviderIdentity(
    string AccountId,
    string DestinationId,
    string DisplayName,
    IReadOnlyList<string> Capabilities,
    DateTimeOffset VerifiedAt,
    string? Username = null);
