using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Import;

namespace OcharoMarketing.Infrastructure.Assets.BackgroundServices;

/// <summary>Runs, at startup, the fill of file ids for assets and exports the migration moved into WoD Files.</summary>
/// <remarks>An unreachable Files leaves them on their local bytes until the next boot, never stops this one.</remarks>
public sealed partial class FilesBackfillBackgroundService(
    IServiceProvider services,
    SqliteImportGate importGate,
    ILogger<FilesBackfillBackgroundService> logger) : IHostedService
{
    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (importGate.IsPending)
        {
            LogBackfillWaiting(importGate.SourcePath);
            return;
        }

        using var scope = services.CreateScope();
        // A run without WoD Files keeps its assets in the local blob folder and has nothing to fill.
        if (scope.ServiceProvider.GetRequiredService<IAssetService>() is not FilesAssetService) return;
        try
        {
            await scope.ServiceProvider.GetRequiredService<FilesAssetBackfill>().RunAsync(cancellationToken);
        }
        catch (Exception exception)
            when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            LogBackfillFailed(exception);
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(EventId = 2601, Level = LogLevel.Information,
        Message = "Marketing's Files backfill waits for import-sqlite to import {Store}")]
    private partial void LogBackfillWaiting(string store);

    [LoggerMessage(EventId = 2602, Level = LogLevel.Warning,
        Message = "Marketing's file ids stay unfilled: WoD Files could not be reached at boot")]
    private partial void LogBackfillFailed(Exception exception);
}
