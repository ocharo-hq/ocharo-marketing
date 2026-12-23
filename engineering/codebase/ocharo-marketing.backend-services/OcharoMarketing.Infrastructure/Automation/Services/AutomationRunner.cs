using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Automation.Enums;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Automation.Repositories;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Infrastructure.Import;
using OcharoMarketing.Infrastructure.Operations.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Automation.Services;

/// <summary>Runs the catalogue sync and the unattended passes; none queues a delivery.</summary>
public sealed partial class AutomationRunner(
    CatalogueSyncService catalogue,
    AutomationService automation,
    IAutomationRepository repository,
    TimeProvider time,
    WorkerHealthService health,
    ILogger<AutomationRunner> logger,
    SqliteImportGate importGate)
{
    /// <summary>The worker name the operations overview reports the unattended passes under.</summary>
    private const string Worker = "automation";

    /// <summary>The most new products one pass drafts; the next passes draft the rest.</summary>
    internal const int DraftPageSize = 60;

    /// <summary>Syncs the catalogue now and drafts the first page of its new products.</summary>
    /// <param name="ct">Token to stop the sync.</param>
    public async Task<CatalogueSyncReport> SyncCatalogueAsync(CancellationToken ct) =>
        await TrySyncCatalogueAsync(ct) ?? throw new AppException(MarketingErrors.WorkspaceBusy());

    public async Task<AutomationRunModel> StatusAsync(CancellationToken ct) =>
        await repository.FindRunAsync(ct) ?? AutomationRunModel.None;

    /// <summary>Runs whatever unattended work is due; returns true when something ran.</summary>
    public async Task<bool> RunDueAsync(CancellationToken ct)
    {
        var settings = await automation.GetAsync(ct);
        var run = await StatusAsync(ct);
        var now = time.GetUtcNow();
        var ran = false;
        if (settings.AutoSyncHours > 0
            && (run.LastSyncAt is null || now - run.LastSyncAt >= TimeSpan.FromHours(settings.AutoSyncHours)))
        {
            ran = true;
            await AttemptAsync(
                AutomationWorkType.CatalogueSync,
                () => TrySyncCatalogueAsync(ct),
                failed => failed with { LastSyncAt = now },
                ct);
        }
        else if (run.PendingDraftProductIds.Length > 0)
        {
            ran = true;
            await AttemptAsync(AutomationWorkType.CatalogueSync, () => TryDraftPendingAsync(ct), failed => failed, ct);
        }

        if (settings.AutoFillDays > 0 && (run.LastFillAt is null || now - run.LastFillAt >= TimeSpan.FromHours(1)))
        {
            ran = true;
            await AttemptAsync(
                AutomationWorkType.SlotFill,
                async () =>
                {
                    if (await automation.TryFillAsync(settings.AutoFillDays, ct) is not { } fill) return;
                    await repository.UpdateRunAsync(
                        done => done with { LastFillAt = now, LastFillPlanned = fill.PlannedIds.Length },
                        ct);
                },
                failed => failed with { LastFillAt = now },
                ct);
        }

        return ran;
    }

    /// <summary>Runs one unattended pass and records its outcome in the worker health, a failure included.</summary>
    public async Task RunScheduledAsync(CancellationToken ct)
    {
        // Until import-sqlite copies the earlier store, a pass would write into the schema it must find empty.
        if (importGate.IsPending)
        {
            LogPassSkipped(importGate.SourcePath);
            return;
        }
        var completed = false;
        try
        {
            if (await RunDueAsync(ct)) LogPassCompleted();
            completed = true;
        }
        finally
        {
            if (completed) health.Completed(Worker);
            else if (!ct.IsCancellationRequested) health.Failed(Worker);
        }
    }

    /// <summary>Syncs the catalogue; null while another sync runs.</summary>
    private async Task<CatalogueSyncReport?> TrySyncCatalogueAsync(CancellationToken ct)
    {
        await using var lease = await repository.TryAcquireAsync(AutomationWorkType.CatalogueSync, ct);
        if (lease is null) return null;

        var settings = await automation.GetAsync(ct);
        var report = await catalogue.SyncAsync(ct, settings.DraftNewCatalogueProducts ? AddPendingAsync : null);
        await repository.UpdateRunAsync(run => run with { LastSyncAt = time.GetUtcNow(), LastSync = report }, ct);

        return (await DraftPendingAsync(settings, ct)).LastSync ?? report;
    }

    /// <summary>Drafts the next page of new products, unless another caller syncs.</summary>
    private async Task TryDraftPendingAsync(CancellationToken ct)
    {
        await using var lease = await repository.TryAcquireAsync(AutomationWorkType.CatalogueSync, ct);
        if (lease is not null) await DraftPendingAsync(await automation.GetAsync(ct), ct);
    }

    /// <summary>Remembers a new product before anything else can fail, so a stopped sync still drafts it.</summary>
    private Task AddPendingAsync(string productId, CancellationToken ct) => repository.UpdateRunAsync(
        run => run with { PendingDraftProductIds = [.. run.PendingDraftProductIds.Append(productId).Distinct()] },
        ct);

    /// <summary>Drafts one page of the waiting products and records each, drafted or skipped.</summary>
    private async Task<AutomationRunModel> DraftPendingAsync(AutomationSettingsModel settings, CancellationToken ct)
    {
        var run = await StatusAsync(ct);
        if (run.PendingDraftProductIds.Length == 0) return run;
        if (!settings.DraftNewCatalogueProducts)
            return await repository.UpdateRunAsync(waiting => waiting with { PendingDraftProductIds = [] }, ct);

        foreach (var productId in run.PendingDraftProductIds.Take(DraftPageSize))
        {
            ct.ThrowIfCancellationRequested();
            string[] draftIds = [], warnings = [];
            try
            {
                draftIds = [(await automation.CreateNewProductDraftAsync(productId, settings, ct)).Id];
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                warnings = [$"{productId}: not drafted. {Describe(exception)}"];
                LogDraftSkipped(exception, productId);
            }

            // Recorded even while the host stops: a draft left unrecorded would be made again.
            run = await repository.UpdateRunAsync(
                waiting => Record(waiting, productId, draftIds, warnings),
                CancellationToken.None);
        }

        return run;
    }

    private static AutomationRunModel Record(
        AutomationRunModel run,
        string productId,
        string[] draftIds,
        string[] warnings) => run with
        {
            PendingDraftProductIds = [.. run.PendingDraftProductIds.Where(id => id != productId)],
            LastSync = run.LastSync is { } sync
                ? sync with { DraftIds = [.. sync.DraftIds, .. draftIds], Warnings = [.. sync.Warnings, .. warnings] }
                : null,
        };

    /// <summary>Runs one step of a pass; a failure is recorded and never stops the next step.</summary>
    private async Task AttemptAsync(
        AutomationWorkType work,
        Func<Task> step,
        Func<AutomationRunModel, AutomationRunModel> onFailure,
        CancellationToken ct)
    {
        try
        {
            await step();
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            LogStepFailed(exception, work);
            await repository.UpdateRunAsync(
                run => onFailure(run) with { LastError = Describe(exception), LastErrorAt = time.GetUtcNow() },
                ct);
        }
    }

    /// <summary>Returns a refusal's own text, and a general one for an unexpected failure.</summary>
    private static string Describe(Exception exception) =>
        exception is AppException refusal ? refusal.Error.Message : "An unexpected error stopped it; see the logs.";

    [LoggerMessage(EventId = 2411, Level = LogLevel.Information,
        Message = "Unattended marketing automation skipped; {StorePath} awaits import-sqlite")]
    private partial void LogPassSkipped(string storePath);

    [LoggerMessage(EventId = 2412, Level = LogLevel.Information,
        Message = "Unattended marketing automation pass completed")]
    private partial void LogPassCompleted();

    [LoggerMessage(EventId = 2413, Level = LogLevel.Warning,
        Message = "Automation step {Work} failed; the pass goes on with the next step")]
    private partial void LogStepFailed(Exception exception, AutomationWorkType work);

    [LoggerMessage(EventId = 2414, Level = LogLevel.Warning,
        Message = "New product {ItemKey} left without a draft; the pass goes on with the rest")]
    private partial void LogDraftSkipped(Exception exception, string itemKey);
}
