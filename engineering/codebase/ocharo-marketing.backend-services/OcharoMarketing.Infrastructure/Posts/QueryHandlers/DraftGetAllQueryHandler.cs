using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Queries;
using OcharoMarketing.Application.Posts.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Infrastructure.Posts.QueryHandlers;

/// <summary>Handles <see cref="DraftGetAllQuery"/>.</summary>
internal sealed class DraftGetAllQueryHandler(IPostRepository posts)
    : IQueryHandler<DraftGetAllQuery, AppResult<PageDto<DraftModel>>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<PageDto<DraftModel>>> HandleAsync(DraftGetAllQuery request, CancellationToken ct)
    {
        var page = await posts.GetDraftPageAsync(request.Filter, request.Page, ct);

        return AppResult<PageDto<DraftModel>>.Ok(page);
    }
}
