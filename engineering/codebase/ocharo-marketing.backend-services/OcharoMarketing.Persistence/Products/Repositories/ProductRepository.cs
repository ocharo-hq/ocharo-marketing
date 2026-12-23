using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Products.Entities;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Persistence.Core.Extensions;
using OcharoMarketing.Persistence.Products.ReadProjections;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Uniqueness;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Uniqueness.Extensions;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Persistence.Products.Repositories;

/// <summary>Accesses the products posts are made from.</summary>
public sealed class ProductRepository(OcharoMarketingDbContext db) : IProductRepository
{
    public async Task<IReadOnlyList<ProductModel>> GetProductsAsync(CancellationToken ct) =>
        (await db.Products.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct)).Select(ToModel).ToArray();

    public Task<PageDto<ProductModel>> GetProductPageAsync(
        ProductFilterModel filter,
        IndexedPaginationModel page,
        CancellationToken ct)
    {
        var rows = db.Database.SqlQuery<ProductReadProjection>(
            $"""
             SELECT
                 id,
                 json::text AS json,
                 json ->> 'name' AS name,
                 withdrawn_at
             FROM marketing.products
             """);
        if (filter.IsWithdrawn is { } withdrawn) rows = rows.Where(x => (x.WithdrawnAt != null) == withdrawn);
        if (filter.SearchText.ToSearchPattern() is { } pattern)
            rows = rows.Where(x => EF.Functions.ILike(x.Id, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.Name, pattern, ListQueryExtensions.Escape));
        return rows.OrderBy(x => x.Id).ToPageAsync(page, x => ToModel(x.Json, x.WithdrawnAt), ct);
    }

    public async Task<ProductModel?> FindProductAsync(string id, CancellationToken ct)
    {
        var row = await db.Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? null : ToModel(row);
    }

    public async Task<bool> UpsertProductAsync(ProductModel product, ProductSourceType source, CancellationToken ct)
    {
        var json = MarketingJson.Write(product with { WithdrawnAt = null });
        try
        {
            var saved = await db.UpsertAsync(
                x => x.Id == product.Id,
                new ProductRecord { Id = product.Id, Json = json, Source = source },
                stored =>
                {
                    stored.Json = json;
                    stored.Source = source;
                    stored.WithdrawnAt = null;
                },
                "pk_products",
                ct);
            return saved.Action == UpsertAction.Inserted;
        }
        finally
        {
            // A product the store refused must not be saved again with the next one of the feed.
            db.ChangeTracker.Clear();
        }
    }

    public async Task<IReadOnlyList<string>> WithdrawAbsentAsync(
        ProductSourceType source,
        IReadOnlyCollection<string> listedIds,
        DateTimeOffset withdrawnAt,
        CancellationToken ct)
    {
        if (source == ProductSourceType.Seed)
            throw new ArgumentException("Only a feed withdraws products; seeds stay.", nameof(source));
        var absent = await db.Products.AsNoTracking()
            .Where(x => x.Source == source && x.WithdrawnAt == null && !listedIds.Contains(x.Id))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync(ct);
        await db.Products
            .Where(x => absent.Contains(x.Id) && x.Source == source && x.WithdrawnAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.WithdrawnAt, withdrawnAt), ct);
        return absent;
    }

    public async Task RestoreListedAsync(IReadOnlyCollection<string> listedIds, CancellationToken ct)
    {
        await db.Products
            .Where(x => x.WithdrawnAt != null && listedIds.Contains(x.Id))
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.WithdrawnAt, (DateTimeOffset?)null), ct);
    }

    /// <summary>Reads a row's document with the withdrawn mark its column holds.</summary>
    private static ProductModel ToModel(ProductRecord row) => ToModel(row.Json, row.WithdrawnAt);

    private static ProductModel ToModel(string json, DateTimeOffset? withdrawnAt)
    {
        return MarketingJson.Read<ProductModel>(json) with { WithdrawnAt = withdrawnAt };
    }
}
