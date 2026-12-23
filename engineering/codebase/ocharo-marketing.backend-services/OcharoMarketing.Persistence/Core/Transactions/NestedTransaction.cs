using Microsoft.EntityFrameworkCore.Storage;

namespace OcharoMarketing.Persistence.Core.Transactions;

/// <summary>Holds a transaction, or a savepoint of the caller's; disposal undoes what was not committed.</summary>
internal sealed class NestedTransaction(IDbContextTransaction transaction, string? savepoint) : IAsyncDisposable
{
    private bool isCommitted;

    /// <summary>Commits the transaction; a savepoint's writes commit with the caller's transaction.</summary>
    /// <param name="ct">Cancels the commit.</param>
    public async Task CommitAsync(CancellationToken ct)
    {
        if (savepoint is null) await transaction.CommitAsync(ct);
        else await transaction.ReleaseSavepointAsync(savepoint, ct);
        isCommitted = true;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (savepoint is null) await transaction.DisposeAsync();
        else if (!isCommitted) await transaction.RollbackToSavepointAsync(savepoint, CancellationToken.None);
    }
}
