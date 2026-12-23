namespace OcharoMarketing.Infrastructure.Core;

/// <summary>Holds the <c>Marketing</c> section: local storage, the origins it reads, the provider switches.</summary>
/// <remarks>The organization this instance serves binds to the API's access options.</remarks>
public sealed class MarketingOptions
{
    /// <summary>The section name.</summary>
    public const string SectionName = "Marketing";

    /// <summary>Turns live delivery to the providers on; off, plans stay plans. A reload applies at once.</summary>
    public bool EnableLivePublishing { get; set; }

    /// <summary>The folder of the local blobs and of an earlier SQLite store, by the working directory.</summary>
    public string DataDirectory { get; set; } = "App_Data";

    /// <summary>The largest asset a person may upload, in bytes; above zero.</summary>
    public long MaximumAssetBytes { get; set; } = 26_214_400;

    /// <summary>The Catalogue origin published products come from; unset, a sync is refused.</summary>
    public string? CatalogueBaseUrl { get; set; }

    /// <summary>Ocharo Blog origin whose RSS feed supplies stories to announce; HTTPS outside Development.</summary>
    public string? BlogBaseUrl { get; set; }

    /// <summary>Lets a person verify a provider account against the provider. Read live.</summary>
    public bool EnableAccountVerification { get; set; }

    /// <summary>Lets the desk read paid provider metrics. Read live.</summary>
    public bool EnableMetricReads { get; set; }

    /// <summary>The most provider metric reads per hour, from 0 to 100. Read live.</summary>
    public int MaximumMetricReadsPerHour { get; set; } = 10;

    /// <summary>The shortest wait between two metric reads of one publication, in seconds; at least 1.</summary>
    public int MetricRefreshCooldownSeconds { get; set; } = 60;

    /// <summary>Each provider's connection revision; raising one revokes the authorizations made before.</summary>
    public Dictionary<string, int> ConnectionRevisions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The time between unattended automation passes; zero or less turns the passes off.</summary>
    public TimeSpan AutomationInterval { get; set; } = TimeSpan.FromMinutes(5);
}
