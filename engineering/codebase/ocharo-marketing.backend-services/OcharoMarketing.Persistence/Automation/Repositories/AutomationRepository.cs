using Microsoft.EntityFrameworkCore;
using Npgsql;
using OcharoMarketing.Application.Automation.Enums;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Automation.Repositories;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Domain.Automation.Entities;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Persistence.Automation.Leases;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Persistence.Automation.Repositories;

/// <summary>Accesses the automation settings, the last unattended passes and the announced Blog stories.</summary>
public sealed class AutomationRepository(OcharoMarketingDbContext db) : IAutomationRepository
{
    private const string RunId = "setting:automation-run";

    public async Task<AutomationSettingsModel?> FindSettingsAsync(CancellationToken ct)
    {
        var row = await db.AutomationSettings.AsNoTracking().SingleOrDefaultAsync(ct);
        return row is null
            ? null
            : MarketingJson.Read<AutomationSettingsModel>(row.Json) with { Revision = row.Revision };
    }

    public async Task<AutomationSettingsModel> SaveSettingsAsync(
        AutomationSettingsModel settings,
        int? expectedRevision,
        CancellationToken ct)
    {
        var json = MarketingJson.Write(settings with { Revision = 0 });
        // One statement decides: it inserts the only row, or updates it at the revision the caller read.
        var saved = await db.Database.SqlQuery<int>(
            $"""
             INSERT INTO marketing.automation_settings AS current (id, revision, json)
             SELECT {AutomationSettingsEntity.SingletonId}, 1, CAST({json} AS jsonb)
             WHERE COALESCE({expectedRevision}, 0) = 0
                OR EXISTS (SELECT 1 FROM marketing.automation_settings)
             ON CONFLICT (id) DO UPDATE SET revision = current.revision + 1, json = excluded.json
             WHERE CAST({expectedRevision} AS integer) IS NULL OR current.revision = {expectedRevision}
             RETURNING revision AS "Value"
             """).ToListAsync(ct);
        return saved is [var revision]
            ? settings with { Revision = revision }
            : throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.StaleRevision,
                    "The automation settings changed. Reload them before saving."));
    }

    public async Task<AutomationRunModel?> FindRunAsync(CancellationToken ct)
    {
        var json = await db.Metadata.AsNoTracking()
            .Where(x => x.Id == RunId)
            .Select(x => x.Json)
            .SingleOrDefaultAsync(ct);
        return json is null ? null : MarketingJson.Read<AutomationRunModel>(json);
    }

    public async Task<AutomationRunModel> UpdateRunAsync(
        Func<AutomationRunModel, AutomationRunModel> update,
        CancellationToken ct)
    {
        // A pass records an item that failed to save; that item must not be saved again with the next one.
        db.ChangeTracker.Clear();
        var none = MarketingJson.Write(AutomationRunModel.None);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO marketing.metadata (id, json) VALUES ({RunId}, CAST({none} AS jsonb))
             ON CONFLICT (id) DO NOTHING
             """,
            ct);
        var stored = await db.Database.SqlQuery<string>(
            $"""
             SELECT CAST(json AS text) AS "Value" FROM marketing.metadata WHERE id = {RunId} FOR UPDATE
             """).ToListAsync(ct);

        var run = update(MarketingJson.Read<AutomationRunModel>(stored[0]));
        var json = MarketingJson.Write(run);
        await db.Metadata
            .Where(x => x.Id == RunId)
            .ExecuteUpdateAsync(row => row.SetProperty(x => x.Json, json), ct);
        await transaction.CommitAsync(ct);
        return run;
    }

    public async Task<IAsyncDisposable?> TryAcquireAsync(AutomationWorkType work, CancellationToken ct)
    {
        var name = $"marketing:automation:{work.ToText()}";
        var lease = new AutomationWorkLease(db, name, isTransactional: db.Database.CurrentTransaction is not null);
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await lease.LockAsync(ct);
            return lease;
        }
        catch (Exception exception)
        {
            await db.Database.CloseConnectionAsync();
            if (exception is PostgresException { SqlState: PostgresErrorCodes.LockNotAvailable }) return null;
            throw;
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> GetAnnouncedStoriesAsync(CancellationToken ct) =>
        await db.AnnouncedStories.AsNoTracking().ToDictionaryAsync(x => x.Link, x => x.DraftId, ct);

    public Task AnnounceStoryAsync(string link, string draftId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO marketing.announced_stories (link, draft_id) VALUES ({link}, {draftId})
             ON CONFLICT (link) DO UPDATE SET draft_id = excluded.draft_id
             """,
            ct);
}
