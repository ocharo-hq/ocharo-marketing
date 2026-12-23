namespace OcharoMarketing.Application.Providers;

/// <summary>Describes evidence obtained from an external operation.</summary>
public enum BrokerOutcome
{
    Succeeded,
    Pending,
    Rejected,
    Unsupported,
    Ambiguous,

    /// <summary>Refers to a call the provider did not take; the same call may be made again.</summary>
    Unavailable
}
