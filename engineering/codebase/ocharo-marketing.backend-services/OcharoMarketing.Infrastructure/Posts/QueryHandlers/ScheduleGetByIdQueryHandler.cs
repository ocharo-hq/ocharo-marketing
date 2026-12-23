using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Queries;
using OcharoMarketing.Application.Posts.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.QueryHandlers;

/// <summary>Handles <see cref="ScheduleGetByIdQuery"/>.</summary>
internal sealed class ScheduleGetByIdQueryHandler(IPostRepository posts)
    : IQueryHandler<ScheduleGetByIdQuery, AppResult<ScheduleModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<ScheduleModel>> HandleAsync(ScheduleGetByIdQuery request, CancellationToken ct)
    {
        var plan = await posts.FindScheduleAsync(request.Id, ct);

        return plan is null
            ? AppResult<ScheduleModel>.Fail(MarketingErrors.NotFound("Plan not found."))
            : AppResult<ScheduleModel>.Ok(plan);
    }
}
