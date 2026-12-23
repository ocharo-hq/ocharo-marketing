using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Infrastructure.Import;

namespace OcharoMarketing.Infrastructure.Core.BackgroundServices;

/// <summary>Runs at startup, then every minute for a while, and takes over the rows an earlier image wrote.</summary>
/// <remarks>A failed pass is logged and never stops the host.</remarks>
public sealed partial class EarlierRowsBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<EarlierRowsBackgroundService> logger,
    TimeProvider time,
    SqliteImportGate importGate) : BackgroundService
{
    /// <summary>How long after its start the host still looks; a replaced container stops well inside it.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>The wait between two passes, so a late enquiry shows within a minute.</summary>
    public static readonly TimeSpan PassEvery = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (importGate.IsPending)
            await Task.Delay(SqliteImportGate.CheckEvery, time, stoppingToken);

        var until = time.GetUtcNow() + Window;
        await AdoptAsync(stoppingToken);
        while (time.GetUtcNow() < until)
        {
            await Task.Delay(PassEvery, time, stoppingToken);
            await AdoptAsync(stoppingToken);
        }
    }

    private async Task AdoptAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var adopted = await scope.ServiceProvider.GetRequiredService<IMarketingRepository>()
                .AdoptEarlierRowsAsync(ct);
            if (adopted > 0)
                LogEnquiriesAdopted(adopted);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            LogAdoptionFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(EventId = 2501, Level = LogLevel.Information,
        Message = "Enquiries taken over from the earlier image: {AdoptedCount}")]
    private partial void LogEnquiriesAdopted(int adoptedCount);

    [LoggerMessage(EventId = 2502, Level = LogLevel.Warning,
        Message = "Rows of the earlier image stay where they are after {ExceptionType}; the next pass retries")]
    private partial void LogAdoptionFailed(string exceptionType);
}
