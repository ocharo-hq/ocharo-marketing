namespace OcharoMarketing.Domain.Deliveries.Enums;

/// <summary>Refers to what a paid provider read was made for.</summary>
public enum MetricReadType
{
    /// <summary>Refers to a read of a post's counters.</summary>
    Metrics,

    /// <summary>Refers to a read that proves an uncertain receipt.</summary>
    Reconciliation,
}
