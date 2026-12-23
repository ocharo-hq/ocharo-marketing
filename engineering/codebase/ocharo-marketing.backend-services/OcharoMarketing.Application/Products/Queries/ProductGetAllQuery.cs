using OcharoMarketing.Application.Products.Models;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Application.Products.Queries;

/// <summary>Represents a query for one page of products by id.</summary>
public sealed record ProductGetAllQuery : IQuery<AppResult<PageDto<ProductModel>>>
{
    /// <summary>Gets which products the list holds.</summary>
    public required ProductFilterModel Filter { get; init; }

    /// <summary>Gets the page.</summary>
    public required IndexedPaginationModel Page { get; init; }
}
