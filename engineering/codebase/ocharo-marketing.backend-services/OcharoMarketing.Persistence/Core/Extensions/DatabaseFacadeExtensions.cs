using Microsoft.EntityFrameworkCore.Infrastructure;
using OcharoMarketing.Persistence.Core.Transactions;

namespace OcharoMarketing.Persistence.Core.Extensions;

/// <summary>Extends the database with transactions that take part in one the caller already opened.</summary>
internal static class DatabaseFacadeExtensions
{
    private const string Savepoint = "nested";

    /// <summary>Begins a transaction, or a savepoint inside the one that is open.</summary>
    /// <param name="database">The database.</param>
    /// <param name="ct">Cancels the start.</param>
    public static async Task<NestedTransaction> BeginNestedAsync(this DatabaseFacade database, CancellationToken ct)
    {
        if (database.CurrentTransaction is not { } outer)
            return new NestedTransaction(await database.BeginTransactionAsync(ct), null);

        await outer.CreateSavepointAsync(Savepoint, ct);
        return new NestedTransaction(outer, Savepoint);
    }
}
