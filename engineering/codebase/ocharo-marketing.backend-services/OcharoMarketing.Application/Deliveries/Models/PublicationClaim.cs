namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Represents a worker's hold on one due publication operation.</summary>
/// <param name="Id">The operation.</param>
/// <param name="ClaimToken">The token every later write of this worker must carry.</param>
/// <param name="Operation">The operation as claimed.</param>
/// <param name="Lease">How long the hold lasts after each write.</param>
/// <param name="Attempt">The operation's attempt number, from 1.</param>
public sealed record PublicationClaim(
    string Id,
    string ClaimToken,
    PublicationOperationModel Operation,
    TimeSpan Lease,
    int Attempt);
