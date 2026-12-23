using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="DraftRestoreCommand"/>.</summary>
internal sealed class DraftRestoreCommandHandler(IPostRepository posts)
    : ICommandHandler<DraftRestoreCommand, AppResult<DraftModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<DraftModel>> HandleAsync(DraftRestoreCommand request, CancellationToken ct)
    {
        var draft = await posts.RestoreDraftAsync(request.Id, ct);

        return AppResult<DraftModel>.Ok(draft);
    }
}
