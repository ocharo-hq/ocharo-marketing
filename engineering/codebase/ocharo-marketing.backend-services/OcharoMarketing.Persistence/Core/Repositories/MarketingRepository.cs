using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Core.Entities;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Domain.Products.Entities;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Persistence.Generations.Extensions;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Uniqueness.Extensions;

namespace OcharoMarketing.Persistence.Core.Repositories;

/// <summary>Accesses the brand, and the bounded reads the workspace view is made of.</summary>
public sealed class MarketingRepository(OcharoMarketingDbContext db) : IMarketingRepository
{
    private const string BrandId = "brand";

    public async Task<BrandModel> GetBrandAsync(CancellationToken ct) =>
        MarketingJson.Read<BrandModel>((await db.Metadata.AsNoTracking().SingleAsync(x => x.Id == BrandId, ct)).Json);

    public async Task SeedAsync(BrandModel brand, IReadOnlyList<ProductModel> products, CancellationToken ct)
    {
        await db.AddIfAbsentAsync(
            x => x.Id == BrandId,
            new MetadataRecord { Id = BrandId, Json = MarketingJson.Write(brand) },
            "pk_metadata",
            ct);
        foreach (var product in products)
            await db.AddIfAbsentAsync(
                x => x.Id == product.Id,
                new ProductRecord
                {
                    Id = product.Id,
                    Json = MarketingJson.Write(product),
                    Source = ProductSourceType.Seed,
                },
                "pk_products",
                ct);
        db.ChangeTracker.Clear();
    }

    public async Task<int> AdoptEarlierRowsAsync(CancellationToken ct)
    {
        var adopted = await db.Database.SqlQuery<int>(
            $"""SELECT marketing.adopt_earlier_rows() AS "Value" """).ToListAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT marketing.settle_cancelled_plans()", ct);
        return adopted.Single();
    }

    public async Task<WorkspaceTotalsModel> CountAsync(CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<WorkspaceTotalsModel>(
            $"""
             SELECT
                 (SELECT count(*)::integer FROM marketing.products) AS products,
                 (SELECT count(*)::integer FROM marketing.assets WHERE archived_at IS NULL) AS assets,
                 (SELECT count(*)::integer FROM marketing.drafts WHERE archived_at IS NULL) AS drafts,
                 (SELECT count(*)::integer FROM marketing.schedules) AS schedules,
                 (SELECT count(*)::integer FROM marketing.generation_jobs) AS generation_jobs,
                 (SELECT count(*)::integer FROM marketing.publication_operations) AS publication_operations
             """).ToListAsync(ct);
        return rows.Single();
    }

    public async Task<IReadOnlyList<PendingJobModel>> GetPendingJobsAsync(CancellationToken ct)
    {
        var rows = await db.GenerationJobs.AsNoTracking()
            .Where(x => x.Status == GenerationJobStatus.Queued || x.Status == GenerationJobStatus.Running)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Kind, x.Status, x.CreatedAt })
            .ToListAsync(ct);
        return rows
            .Select(x => new PendingJobModel
            {
                Id = x.Id,
                Kind = x.Kind,
                Status = x.Status,
                CreatedAt = DateTimeOffset.FromUnixTimeMilliseconds(x.CreatedAt),
            })
            .ToArray();
    }

    public async Task<IReadOnlyList<GenerationJobModel>> GetLatestJobsAsync(int limit, CancellationToken ct)
    {
        var latest = db.GenerationJobs.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Take(limit)
            .Select(x => x.Id);
        return await db.GenerationJobs.AsNoTracking()
            .Where(x => x.Status == GenerationJobStatus.Queued
                || x.Status == GenerationJobStatus.Running
                || x.Status == GenerationJobStatus.Unknown
                || latest.Contains(x.Id))
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToModelsAsync(ct);
    }

    public async Task<IReadOnlyList<PublicationOperationModel>> GetOperationsAsync(
        IReadOnlyCollection<string> scheduleIds,
        CancellationToken ct)
    {
        var named = scheduleIds.ToArray();
        var rows = await db.PublicationOperations.AsNoTracking()
            .Where(x => named.Contains(x.ScheduleId))
            .OrderByDescending(x => x.DueAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Json)
            .ToListAsync(ct);
        return rows.Select(MarketingJson.Read<PublicationOperationModel>).ToArray();
    }
}
