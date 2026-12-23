using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OcharoMarketing.Infrastructure.Deliveries.Services;
using OcharoMarketing.Infrastructure.Import;
using OcharoMarketing.Infrastructure.Operations.Services;

namespace OcharoMarketing.Infrastructure.Deliveries.BackgroundServices;

/// <summary>Runs the due posts an operator queued, one at a time, looking for the next every two seconds.</summary>
/// <remarks>A failed pass is logged and never stops the host; the stored state decides what is recovered.</remarks>
public sealed partial class PublicationBackgroundService(
    IServiceScopeFactory scopes,
    ILogger<PublicationBackgroundService> logger,
    WorkerHealthService health,
    SqliteImportGate importGate) : BackgroundService
{
    private const string HealthId = "publication";
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FailureDelay = TimeSpan.FromSeconds(3);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        health.Started(HealthId);
        var isWaiting = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // The import copies only into an empty schema, which recovery and claims would write to.
                if (importGate.IsPending)
                {
                    if (!isWaiting) LogPublicationsWaiting(importGate.SourcePath);
                    isWaiting = true;
                    await Task.Delay(SqliteImportGate.CheckEvery, stoppingToken);
                    continue;
                }

                isWaiting = false;
                using var scope = scopes.CreateScope();
                var worked = await scope.ServiceProvider
                    .GetRequiredService<PublicationService>()
                    .ProcessNextAsync(stoppingToken);
                health.Completed(HealthId);
                if (!worked) await Task.Delay(IdleDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception exception)
            {
                health.Failed(HealthId);
                LogPassFailed(exception.GetType().Name, (long)FailureDelay.TotalMilliseconds);
                await Task.Delay(FailureDelay, stoppingToken);
            }
        }
    }

    [LoggerMessage(EventId = 3111, Level = LogLevel.Information,
        Message = "Publications wait for import-sqlite to import {Store}")]
    private partial void LogPublicationsWaiting(string store);

    [LoggerMessage(EventId = 3112, Level = LogLevel.Warning,
        Message = "Publication pass failed with {ExceptionType}; retrying in {DelayMs}ms")]
    private partial void LogPassFailed(string exceptionType, long delayMs);
}
