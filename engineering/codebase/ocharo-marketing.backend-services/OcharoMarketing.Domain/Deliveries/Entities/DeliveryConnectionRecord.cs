using OcharoMarketing.Domain.Deliveries.Enums;

namespace OcharoMarketing.Domain.Deliveries.Entities;

/// <summary>Persists delivery evidence independently of provider secrets.</summary>
public sealed class DeliveryConnectionRecord
{
    public string Id { get; set; } = "";
    public int Revision { get; set; }
    public ConnectionVerificationStatus VerificationStatus { get; set; }
    public string SafeMessage { get; set; } = "";
    public string ConfigurationStamp { get; set; } = "";
    public string Json { get; set; } = "";
}
