namespace OcharoMarketing.Infrastructure.Scanning.Constants;

/// <summary>Holds the source analysis limits.</summary>
internal static class SourceAnalysisConstants
{
    /// <summary>How long an analysis may stay pending; longer than the longest provider call.</summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);
}
