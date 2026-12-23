using OcharoMarketing.Domain.Scanning;

namespace OcharoMarketing.Application.Scanning.Repositories;

/// <summary>Persists analysis intents and guards review revisions.</summary>
public interface ISourceAnalysisRepository
{
    Task<SourceAnalysisRecord?> FindAsync(string id, CancellationToken ct);
    Task<IReadOnlyList<SourceAnalysisRecord>> ListAsync(CancellationToken ct);
    Task<bool> TryCreateAsync(SourceAnalysisRecord record, CancellationToken ct);
    Task UpdateAsync(SourceAnalysisRecord record, int expectedRevision, CancellationToken ct);

    /// <summary>Marks unknown each analysis still pending since before a time, and returns their count.</summary>
    /// <param name="startedBefore">The latest start of an expired analysis.</param>
    /// <param name="message">The reason each one carries.</param>
    /// <param name="now">The current time.</param>
    /// <param name="ct">Cancels the write.</param>
    Task<int> ExpirePendingAsync(
        DateTimeOffset startedBefore,
        string message,
        DateTimeOffset now,
        CancellationToken ct);
}
