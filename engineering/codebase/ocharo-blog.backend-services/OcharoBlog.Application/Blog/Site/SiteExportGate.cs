using OcharoBlog.Application.Blog.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Lets one static export be built at a time, since each reads every image of a site.</summary>
/// <param name="time">The clock a turn is waited on.</param>
public sealed class SiteExportGate(TimeProvider time)
{
    /// <summary>Holds how long an export waits for the one before it.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim turn = new(1, 1);

    /// <summary>Builds an export in its turn; refuses it when the one before takes too long.</summary>
    /// <param name="export">Builds the export.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task<Result<Stream>> RunAsync(Func<Task<Result<Stream>>> export, CancellationToken ct)
    {
        if (!await IsTurnAsync(ct))
            return Result<Stream>.Fail(BlogErrors.Busy("Another export is being built. Try again in a minute."));
        try
        {
            return await export();
        }
        finally
        {
            turn.Release();
        }
    }

    private async Task<bool> IsTurnAsync(CancellationToken ct)
    {
        using var patience = new CancellationTokenSource(Patience, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, patience.Token);
        try
        {
            await turn.WaitAsync(either.Token);
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }
}
