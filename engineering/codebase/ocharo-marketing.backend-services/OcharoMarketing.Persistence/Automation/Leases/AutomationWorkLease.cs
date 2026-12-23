using System.Data;
using Microsoft.EntityFrameworkCore;

namespace OcharoMarketing.Persistence.Automation.Leases;

/// <summary>Holds one kind of automation work for its caller until disposal, or until its transaction ends.</summary>
/// <remarks>Inside a transaction the lock must outlive the disposal: the writes are not visible before it.</remarks>
internal sealed class AutomationWorkLease(OcharoMarketingDbContext db, string name, bool isTransactional)
    : IAsyncDisposable
{
    private bool isReleased;

    /// <summary>Takes the lock on the open connection, waiting at most ten seconds.</summary>
    /// <param name="ct">Cancels the wait.</param>
    public Task LockAsync(CancellationToken ct) => isTransactional
        ? db.Database.ExecuteSqlAsync(
            $"""
             SET LOCAL lock_timeout = '10s';
             SELECT pg_advisory_xact_lock(hashtextextended({name}, 0));
             SET LOCAL lock_timeout TO DEFAULT;
             """,
            ct)
        : db.Database.ExecuteSqlAsync(
            $"""
             SET lock_timeout = '10s';
             SELECT pg_advisory_lock(hashtextextended({name}, 0));
             RESET lock_timeout;
             """,
            ct);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (isReleased) return;
        isReleased = true;

        try
        {
            // The server drops the lock of a lost connection by itself, and a transaction's with its end.
            if (!isTransactional && db.Database.GetDbConnection().State == ConnectionState.Open)
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_unlock(hashtextextended({name}, 0))",
                    CancellationToken.None);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
