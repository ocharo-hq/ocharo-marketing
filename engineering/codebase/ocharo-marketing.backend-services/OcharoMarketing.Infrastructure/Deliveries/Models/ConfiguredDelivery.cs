using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace OcharoMarketing.Infrastructure.Deliveries.Models;

/// <summary>Holds internal configured identity guards; never serialize this record in API responses.</summary>
public sealed record ConfiguredDelivery(
    string Provider,
    string AccountId,
    string DestinationId,
    bool Configured,
    bool PublishEnabled,
    bool MetricReadsEnabled,
    string ConfigurationStamp,
    bool ReloadRequired = false);
