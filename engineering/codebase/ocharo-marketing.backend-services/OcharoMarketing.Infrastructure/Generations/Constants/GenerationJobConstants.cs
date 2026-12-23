namespace OcharoMarketing.Infrastructure.Generations.Constants;

/// <summary>Holds the generation worker's timings.</summary>
internal static class GenerationJobConstants
{
    /// <summary>How long a claim holds; longer than the longest provider call with its save.</summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(15);

    /// <summary>The wait before an idle lane looks again.</summary>
    internal static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);

    /// <summary>The wait after a lane could not reach its store.</summary>
    internal static readonly TimeSpan FailureDelay = TimeSpan.FromSeconds(3);

    /// <summary>The longest write that records an outcome after the run itself was stopped.</summary>
    internal static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The wait before paid images are stored a second time; it doubles with each failure.</summary>
    internal static readonly TimeSpan FirstStoreDelay = TimeSpan.FromSeconds(30);

    /// <summary>The longest wait between two tries at storing paid images.</summary>
    internal static readonly TimeSpan MaximumStoreDelay = TimeSpan.FromMinutes(15);
}
