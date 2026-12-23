using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Queries;
using OcharoMarketing.Application.Assets.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Infrastructure.Assets.QueryHandlers;

/// <summary>Handles <see cref="AssetGetAllQuery"/>.</summary>
internal sealed class AssetGetAllQueryHandler(IAssetRepository assets)
    : IQueryHandler<AssetGetAllQuery, AppResult<PageDto<AssetModel>>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<PageDto<AssetModel>>> HandleAsync(AssetGetAllQuery request, CancellationToken ct)
    {
        var page = await assets.GetAssetPageAsync(request.Filter, request.Page, ct);

        return AppResult<PageDto<AssetModel>>.Ok(page);
    }
}
