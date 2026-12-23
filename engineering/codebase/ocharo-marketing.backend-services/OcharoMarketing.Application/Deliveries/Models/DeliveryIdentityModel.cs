namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Represents a verified connection: the account, where it posts, and what it may do there.</summary>
/// <param name="ConnectionId">The connection's id.</param>
/// <param name="Provider">The provider's key.</param>
/// <param name="Revision">The verification's revision; a changed identity raises it.</param>
/// <param name="AccountId">The provider's numeric id of the account.</param>
/// <param name="DestinationId">The numeric id of the channel or profile the account posts to.</param>
/// <param name="DisplayName">The name an operator reads.</param>
/// <param name="Capabilities">What the account may publish and read.</param>
/// <param name="VerifiedAt">When the provider answered.</param>
/// <param name="Username">The destination's public name; none for a private channel or an earlier row.</param>
public sealed record DeliveryIdentityModel(
    string ConnectionId,
    string Provider,
    int Revision,
    string AccountId,
    string DestinationId,
    string DisplayName,
    string[] Capabilities,
    DateTimeOffset VerifiedAt,
    string? Username = null);
