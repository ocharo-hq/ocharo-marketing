using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Scanning.Services;
using OcharoMarketing.Infrastructure.Import;
using OcharoMarketing.Infrastructure.Scanning.Constants;

namespace OcharoMarketing.Infrastructure.Scanning.BackgroundServices;

/// <summary>Runs the settling of interrupted source analyses at startup, and once more a lease later.</summary>
/// <remarks>A failed pass is logged and never stops the host; the next pass or start settles the rest.</remarks>
public sealed partial class SourceAnalysisRecoveryBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<SourceAnalysisRecoveryBackgroundService> logger,
    TimeProvider time,
    SqliteImportGate importGate) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (importGate.IsPending)
            await Task.Delay(SqliteImportGate.CheckEvery, time, stoppingToken);

        await ExpireAsync(stoppingToken);
        // An analysis begun just before this start is still inside its lease on the first pass.
        await Task.Delay(SourceAnalysisConstants.Lease, time, stoppingToken);
        await ExpireAsync(stoppingToken);
    }

    private async Task ExpireAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var expired = await scope.ServiceProvider.GetRequiredService<ISourceAnalysisService>()
                .ExpireInterruptedAsync(ct);
            if (expired > 0)
                LogAnalysesExpired(expired);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            LogExpiryFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(EventId = 5201, Level = LogLevel.Information,
        Message = "Interrupted source analyses marked unknown: {ExpiredCount}")]
    private partial void LogAnalysesExpired(int expiredCount);

    [LoggerMessage(EventId = 5202, Level = LogLevel.Warning,
        Message = "Interrupted source analyses stay pending after {ExceptionType}; a later pass retries")]
    private partial void LogExpiryFailed(string exceptionType);
}
