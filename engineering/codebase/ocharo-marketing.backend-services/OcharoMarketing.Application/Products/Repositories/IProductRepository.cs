using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Products.Enums;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Application.Products.Repositories;

/// <summary>Accesses the products posts are made from.</summary>
public interface IProductRepository
{
    Task<IReadOnlyList<ProductModel>> GetProductsAsync(CancellationToken cancellationToken);

    /// <summary>Reads one page of products by id.</summary>
    Task<PageDto<ProductModel>> GetProductPageAsync(
        ProductFilterModel filter,
        IndexedPaginationModel page,
        CancellationToken cancellationToken);

    Task<ProductModel?> FindProductAsync(string id, CancellationToken cancellationToken);

    /// <summary>Inserts or replaces a product a feed lists, and clears its withdrawn mark; true when new.</summary>
    Task<bool> UpsertProductAsync(ProductModel product, ProductSourceType source, CancellationToken cancellationToken);

    /// <summary>Marks a feed's products it no longer lists withdrawn, and returns their ids; seeds stay.</summary>
    /// <param name="source">The feed.</param>
    /// <param name="listedIds">Every id the feed lists, from a complete read.</param>
    /// <param name="withdrawnAt">When the feed was read.</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    Task<IReadOnlyList<string>> WithdrawAbsentAsync(
        ProductSourceType source,
        IReadOnlyCollection<string> listedIds,
        DateTimeOffset withdrawnAt,
        CancellationToken cancellationToken);

    /// <summary>Clears the withdrawn mark of the products a feed lists again.</summary>
    /// <param name="listedIds">The ids listed in any language; a partial read is enough.</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    Task RestoreListedAsync(IReadOnlyCollection<string> listedIds, CancellationToken cancellationToken);
}
