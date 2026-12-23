using OcharoMarketing.Application.Inquiries.Enums;

namespace OcharoMarketing.Application.Inquiries.Services;

/// <summary>Defines the check that the catalogue publishes a piece.</summary>
public interface IPublishedProductVerifier
{
    Task<ProductPublicationStatus> VerifyAsync(string productId, CancellationToken ct);
}
