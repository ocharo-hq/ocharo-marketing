using Microsoft.EntityFrameworkCore;
using Npgsql;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Scanning.Repositories;
using OcharoMarketing.Domain.Scanning;
using OcharoMarketing.Domain.Scanning.Enums;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Persistence.Scanning.Repositories;

/// <summary>Stores analysis evidence with compare-and-swap review updates.</summary>
public sealed class SourceAnalysisRepository(OcharoMarketingDbContext database) : ISourceAnalysisRepository
{
    public Task<SourceAnalysisRecord?> FindAsync(string id, CancellationToken ct)
    {
        return database.Set<SourceAnalysisRecord>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<IReadOnlyList<SourceAnalysisRecord>> ListAsync(CancellationToken ct)
    {
        SourceAnalysisRecord[] records = await database.Set<SourceAnalysisRecord>().AsNoTracking().ToArrayAsync(ct);
        return records.OrderByDescending(x => x.CreatedAt).ToArray();
    }

    public async Task<bool> TryCreateAsync(SourceAnalysisRecord record, CancellationToken ct)
    {
        database.Add(record);
        try
        {
            await database.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException error)
            when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
        finally
        {
            database.Entry(record).State = EntityState.Detached;
        }
    }

    public async Task UpdateAsync(SourceAnalysisRecord record, int expectedRevision, CancellationToken ct)
    {
        int updated = await database.Set<SourceAnalysisRecord>()
            .Where(x => x.Id == record.Id && x.Revision == expectedRevision)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Revision, record.Revision)
                .SetProperty(x => x.Status, record.Status)
                .SetProperty(x => x.Model, record.Model)
                .SetProperty(x => x.SuggestedText, record.SuggestedText)
                .SetProperty(x => x.ReviewedText, record.ReviewedText)
                .SetProperty(x => x.Message, record.Message)
                .SetProperty(x => x.UpdatedAt, record.UpdatedAt)
                .SetProperty(x => x.ReviewedAt, record.ReviewedAt), ct);
        if (updated != 1)
        {
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.StaleRevision,
                "Analysis changed. Reload before saving this review."));
        }
    }

    public Task<int> ExpirePendingAsync(
        DateTimeOffset startedBefore,
        string message,
        DateTimeOffset now,
        CancellationToken ct)
    {
        return database.Set<SourceAnalysisRecord>()
            .Where(x => x.Status == SourceAnalysisStatus.Pending && x.CreatedAt <= startedBefore)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Revision, x => x.Revision + 1)
                .SetProperty(x => x.Status, SourceAnalysisStatus.Unknown)
                .SetProperty(x => x.Message, message)
                .SetProperty(x => x.UpdatedAt, now), ct);
    }
}
