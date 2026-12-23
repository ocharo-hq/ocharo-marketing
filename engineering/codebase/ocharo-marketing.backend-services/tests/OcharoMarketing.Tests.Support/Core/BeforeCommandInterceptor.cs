using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace OcharoMarketing.Tests.Support.Core;

/// <summary>Runs an action once, right before the first command whose text holds a fragment.</summary>
public sealed class BeforeCommandInterceptor(string fragment, Func<Task> act) : DbCommandInterceptor
{
    private int runs;

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken ct = default)
    {
        await RunAsync(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken ct = default)
    {
        await RunAsync(command);
        return result;
    }

    private async Task RunAsync(DbCommand command)
    {
        if (command.CommandText.Contains(fragment) && Interlocked.Exchange(ref runs, 1) == 0) await act();
    }
}
