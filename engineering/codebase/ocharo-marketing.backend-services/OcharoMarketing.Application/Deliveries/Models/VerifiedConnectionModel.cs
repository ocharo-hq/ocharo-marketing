namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Represents a saved account verification.</summary>
/// <param name="Identity">The verified identity, at its stored revision.</param>
/// <param name="HeldCount">How many queued posts the verification held.</param>
public sealed record VerifiedConnectionModel(DeliveryIdentityModel Identity, int HeldCount);
