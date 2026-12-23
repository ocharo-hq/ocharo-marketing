using OcharoMarketing.Application.Deliveries.Models;

namespace OcharoMarketing.Application.Generations.Services;

/// <summary>Defines the server's configured provider connections, without their credentials.</summary>
public interface IExternalMarketingService
{
    /// <summary>Gets every provider connection and its setup state.</summary>
    IReadOnlyList<ConnectionModel> GetConnections();

    /// <summary>Tells whether an image or text provider is enabled and has its key.</summary>
    /// <param name="provider">The provider's key.</param>
    bool CanGenerate(string provider);
}
