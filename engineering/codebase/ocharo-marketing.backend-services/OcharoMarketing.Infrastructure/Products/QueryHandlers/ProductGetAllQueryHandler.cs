using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Application.Products.Queries;
using OcharoMarketing.Application.Products.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Infrastructure.Products.QueryHandlers;

/// <summary>Handles <see cref="ProductGetAllQuery"/>.</summary>
internal sealed class ProductGetAllQueryHandler(IProductRepository products)
    : IQueryHandler<ProductGetAllQuery, AppResult<PageDto<ProductModel>>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<PageDto<ProductModel>>> HandleAsync(
        ProductGetAllQuery request,
        CancellationToken ct)
    {
        var page = await products.GetProductPageAsync(request.Filter, request.Page, ct);

        return AppResult<PageDto<ProductModel>>.Ok(page);
    }
}
