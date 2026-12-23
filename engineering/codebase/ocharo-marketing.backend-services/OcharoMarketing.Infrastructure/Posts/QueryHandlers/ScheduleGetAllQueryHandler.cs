using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Queries;
using OcharoMarketing.Application.Posts.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Infrastructure.Posts.QueryHandlers;

/// <summary>Handles <see cref="ScheduleGetAllQuery"/>.</summary>
internal sealed class ScheduleGetAllQueryHandler(IPostRepository posts)
    : IQueryHandler<ScheduleGetAllQuery, AppResult<PageDto<ScheduleModel>>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<PageDto<ScheduleModel>>> HandleAsync(
        ScheduleGetAllQuery request,
        CancellationToken ct)
    {
        var page = await posts.GetSchedulePageAsync(request.Filter, request.Page, ct);

        return AppResult<PageDto<ScheduleModel>>.Ok(page);
    }
}
