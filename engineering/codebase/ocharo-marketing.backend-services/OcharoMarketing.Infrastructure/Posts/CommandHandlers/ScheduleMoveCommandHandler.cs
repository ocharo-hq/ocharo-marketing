using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Infrastructure.Posts.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="ScheduleMoveCommand"/>, and answers with the channel limits the plan breaks.</summary>
internal sealed class ScheduleMoveCommandHandler(MarketingService posts)
    : ICommandHandler<ScheduleMoveCommand, AppResult<ScheduleModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<ScheduleModel>> HandleAsync(ScheduleMoveCommand request, CancellationToken ct)
    {
        var plan = await posts.MoveAsync(request.Id, request.ExpectedScheduledAt, request.ScheduledAt, ct);

        return AppResult<ScheduleModel>.Ok(await posts.ExplainLimitsAsync(plan, ct));
    }
}
