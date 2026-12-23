using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Domain.Assets.Entities;
using OcharoMarketing.Persistence.Assets.ReadProjections;
using OcharoMarketing.Persistence.Core.Extensions;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Uniqueness.Extensions;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Persistence.Assets.Repositories;

/// <summary>Accesses stored assets and the export files of approved drafts.</summary>
public sealed class AssetRepository(OcharoMarketingDbContext db) : IAssetRepository
{
    /// <summary>The most users a refusal names one by one.</summary>
    private const int MaximumNamedUsers = 3;

    public async Task<IReadOnlyList<AssetModel>> GetAssetsAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        var named = ids.ToArray();
        var rows = await db.Assets.AsNoTracking()
            .Where(x => named.Contains(x.Id))
            .OrderBy(x => x.Id)
            .Select(x => x.Json)
            .ToListAsync(ct);
        return rows.Select(MarketingJson.Read<AssetModel>).ToArray();
    }

    public async Task<IReadOnlyList<AssetModel>> GetLatestAssetsAsync(
        int limit,
        IReadOnlyCollection<string> ids,
        CancellationToken ct)
    {
        var named = ids.ToArray();
        var latest = AssetRows()
            .Where(x => x.ArchivedAt == null)
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Take(limit)
            .Select(x => x.Id);
        var rows = await AssetRows()
            .Where(x => latest.Contains(x.Id) || named.Contains(x.Id))
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Json)
            .ToListAsync(ct);
        return rows.Select(MarketingJson.Read<AssetModel>).ToArray();
    }

    public Task<PageDto<AssetModel>> GetAssetPageAsync(
        AssetFilterModel filter,
        IndexedPaginationModel page,
        CancellationToken ct)
    {
        // Two shapes, not one comparison: each reads its own partial index.
        var rows = filter.IsArchived
            ? AssetRows().Where(x => x.ArchivedAt != null)
            : AssetRows().Where(x => x.ArchivedAt == null);
        if (!string.IsNullOrWhiteSpace(filter.Role)) rows = rows.Where(x => x.Role == filter.Role);
        if (filter.SearchText.ToSearchPattern() is { } pattern)
            rows = rows.Where(x => EF.Functions.ILike(x.FileName, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.Provenance, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.Role, pattern, ListQueryExtensions.Escape));
        return rows
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Json)
            .ToPageAsync(page, MarketingJson.Read<AssetModel>, ct);
    }

    public Task<AssetRecord?> FindAssetAsync(string id, CancellationToken ct) =>
        db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);

    public async Task<AssetRecord> SaveAssetAsync(
        AssetModel asset,
        string blobPath,
        CancellationToken ct,
        string? fileId = null)
    {
        var createdAt = asset.CreatedAt ?? DateTimeOffset.UtcNow;
        var row = new AssetRecord
        {
            Id = asset.Id,
            Json = MarketingJson.Write(asset with { CreatedAt = createdAt }),
            BlobPath = blobPath,
            FileId = fileId,
            CreatedAt = createdAt,
            ArchivedAt = asset.ArchivedAt,
        };
        try
        {
            var saved = await db.AddIfAbsentAsync(
                x => x.Id == asset.Id,
                row,
                "pk_assets",
                ct);
            return saved.Entity;
        }
        finally
        {
            // An asset the store refused must not be saved again with the next one of a feed.
            db.ChangeTracker.Clear();
        }
    }

    public async Task<AssetModel> ArchiveAssetAsync(string id, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var asset = MarketingJson.Read<AssetModel>((await LockAssetAsync(id, ct)).Json);
        if (asset.ArchivedAt is not null) return asset;
        await RequireUnusedAsync(id, includePast: false, ct);
        var archived = await WriteArchiveMarkAsync(asset with { ArchivedAt = now.ToUniversalTime() }, ct);
        await transaction.CommitAsync(ct);
        return archived;
    }

    public async Task<AssetModel> RestoreAssetAsync(string id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var asset = MarketingJson.Read<AssetModel>((await LockAssetAsync(id, ct)).Json);
        if (asset.ArchivedAt is null) return asset;
        var restored = await WriteArchiveMarkAsync(asset with { ArchivedAt = null }, ct);
        await transaction.CommitAsync(ct);
        return restored;
    }

    public async Task<AssetRecord> DeleteAssetAsync(string id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var row = await LockAssetAsync(id, ct);
        await RequireUnusedAsync(id, includePast: true, ct);
        await db.Assets.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        return row;
    }

    public async Task<IReadOnlyList<CardOriginModel>> GetCardOriginsAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken ct)
    {
        var named = ids.ToArray();
        return await db.Database.SqlQuery<CardOriginModel>(
            $"""
             SELECT DISTINCT ON (output.asset_id)
                 output.asset_id,
                 job.json ->> 'prompt' AS title,
                 product.json ->> 'name' AS product_name,
                 job.payload_json ->> 'presetId' AS preset_id
             FROM marketing.generation_jobs AS job
             CROSS JOIN LATERAL jsonb_array_elements_text(job.json -> 'outputAssetIds') AS output (asset_id)
             LEFT JOIN marketing.products AS product
                 ON product.id = job.json ->> 'productId'
             WHERE job.kind = 'card'
                 AND job.status = 'completed'
                 AND output.asset_id = ANY({named})
             ORDER BY output.asset_id, job.created_at DESC
             """).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AssetRecord>> GetAssetsWithoutFileAsync(CancellationToken ct) =>
        await db.Assets.AsNoTracking().Where(x => x.FileId == null).ToListAsync(ct);

    public async Task SetAssetFileAsync(string id, string fileId, CancellationToken ct)
    {
        await db.Assets.Where(x => x.Id == id).ExecuteUpdateAsync(set => set.SetProperty(x => x.FileId, fileId), ct);
        db.ChangeTracker.Clear();
    }

    public Task<ExportFileRecord?> FindExportFileAsync(string draftId, int revision, CancellationToken ct) =>
        db.ExportFiles.AsNoTracking().SingleOrDefaultAsync(x => x.DraftId == draftId && x.Revision == revision, ct);

    public async Task<ExportFileRecord> SaveExportFileAsync(ExportFileRecord file, CancellationToken ct)
    {
        var saved = await db.AddIfAbsentAsync(
            x => x.DraftId == file.DraftId && x.Revision == file.Revision,
            file,
            "pk_export_files",
            ct);
        db.ChangeTracker.Clear();
        return saved.Entity;
    }

    /// <summary>Reads every asset with the fields its document holds for filters and order.</summary>
    private IQueryable<AssetReadProjection> AssetRows()
    {
        return db.Database.SqlQuery<AssetReadProjection>(
            $"""
             SELECT
                 id,
                 json::text AS json,
                 json ->> 'fileName' AS file_name,
                 json ->> 'provenance' AS provenance,
                 json ->> 'role' AS role,
                 created_at,
                 archived_at
             FROM marketing.assets
             """);
    }

    /// <summary>Holds an asset's row until the transaction ends, so no draft takes it meanwhile.</summary>
    private async Task<AssetRecord> LockAssetAsync(string id, CancellationToken ct)
    {
        var rows = await RelationalQueryableExtensions
            .FromSql(db.Assets, $"SELECT * FROM marketing.assets WHERE id = {id} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(ct);
        return rows.SingleOrDefault() ?? throw new AppException(MarketingErrors.NotFound("Asset not found."));
    }

    /// <summary>Refuses while a record uses the asset, naming the first ones.</summary>
    /// <param name="id">The asset.</param>
    /// <param name="includePast">Whether archived posts, past plans and saved analyses count too.</param>
    /// <param name="ct">Token to cancel the read.</param>
    private async Task RequireUnusedAsync(string id, bool includePast, CancellationToken ct)
    {
        var users = await db.Database.SqlQuery<AssetUserReadProjection>(
            $"""
             SELECT 'product' AS kind, json ->> 'name' AS name, FALSE AS is_past
             FROM marketing.products
             WHERE json ->> 'heroAssetId' = {id}
                 OR json -> 'assetIds' @> to_jsonb({id}::text)
             UNION ALL
             SELECT 'post', json ->> 'title', (json ->> 'archivedAt') IS NOT NULL
             FROM marketing.drafts
             WHERE json -> 'mediaIds' @> to_jsonb({id}::text)
                 OR json #>> ARRAY['composition', 'fabricAssetId'] = {id}
             UNION ALL
             SELECT
                 'planned post',
                 revision.json ->> 'title',
                 plan.status IN ('published', 'failed')
                     OR plan.status = 'planned' AND plan.scheduled_at < now()
             FROM marketing.schedules AS plan
             JOIN marketing.draft_revisions AS revision
                 ON revision.draft_id = plan.draft_id
                 AND revision.revision = plan.draft_revision
             WHERE plan.status <> 'cancelled'
                 AND revision.json -> 'mediaIds' @> to_jsonb({id}::text)
             UNION ALL
             SELECT 'waiting ' || kind || ' job', left(json ->> 'prompt', 60), FALSE
             FROM marketing.generation_jobs
             WHERE status IN ('queued', 'running')
                 AND (payload_json -> 'referenceAssetIds' @> to_jsonb({id}::text)
                     OR payload_json #>> ARRAY['recipe', 'hero', 'assetId'] = {id}
                     OR payload_json #>> ARRAY['recipe', 'fabric', 'assetId'] = {id})
             UNION ALL
             SELECT 'source analysis', left(prompt, 60), TRUE
             FROM marketing.source_analyses
             WHERE sources_json @> jsonb_build_array(jsonb_build_object('AssetId', {id}::text))
             """)
            .Where(x => includePast || !x.IsPast)
            .Distinct()
            .OrderBy(x => x.IsPast)
            .ThenBy(x => x.Kind)
            .ThenBy(x => x.Name)
            .ToListAsync(ct);
        if (users.Count == 0) return;
        var named = string.Join(", ", users.Take(MaximumNamedUsers).Select(x => $"{x.Kind} “{x.Name}”"));
        var more = users.Count > MaximumNamedUsers ? $" and {users.Count - MaximumNamedUsers} more" : "";
        var advice = users.All(x => x.IsPast) ? "Archive it instead: they keep it." : "Take it out of there first.";
        throw new AppException(MarketingErrors.Conflict(
            ConflictReasonConstants.ImageInUse,
            $"This image is in use: {named}{more}. {advice}"));
    }

    private async Task<AssetModel> WriteArchiveMarkAsync(AssetModel asset, CancellationToken ct)
    {
        var json = MarketingJson.Write(asset);
        await db.Assets.Where(x => x.Id == asset.Id)
            .ExecuteUpdateAsync(
                update => update.SetProperty(x => x.ArchivedAt, asset.ArchivedAt).SetProperty(x => x.Json, json),
                ct);
        return asset;
    }
}
