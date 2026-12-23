using OcharoMarketing.Application.Assets.Models;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Application.Assets.Queries;

/// <summary>Represents a query for one page of assets, newest first.</summary>
public sealed record AssetGetAllQuery : IQuery<AppResult<PageDto<AssetModel>>>
{
    /// <summary>Gets which assets the list holds.</summary>
    public required AssetFilterModel Filter { get; init; }

    /// <summary>Gets the page.</summary>
    public required IndexedPaginationModel Page { get; init; }
}
