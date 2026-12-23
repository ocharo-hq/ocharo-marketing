using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Infrastructure.Posts.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="DraftScheduleCommand"/>, and answers with the channel limits the plan breaks.</summary>
internal sealed class DraftScheduleCommandHandler(MarketingService posts)
    : ICommandHandler<DraftScheduleCommand, AppResult<ScheduleModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<ScheduleModel>> HandleAsync(DraftScheduleCommand request, CancellationToken ct)
    {
        var plan = await posts.ScheduleAsync(request.Id, request.Input, ct);

        return AppResult<ScheduleModel>.Ok(await posts.ExplainLimitsAsync(plan, ct));
    }
}
