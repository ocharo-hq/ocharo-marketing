using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Infrastructure.Posts.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="DraftApproveCommand"/>, and answers with the channel limits the draft breaks.</summary>
internal sealed class DraftApproveCommandHandler(MarketingService posts)
    : ICommandHandler<DraftApproveCommand, AppResult<DraftModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<DraftModel>> HandleAsync(DraftApproveCommand request, CancellationToken ct)
    {
        var draft = await posts.ApproveAsync(request.Id, request.ExpectedRevision, ct);

        return AppResult<DraftModel>.Ok(await posts.ExplainLimitsAsync(draft, ct));
    }
}
