using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="DraftArchiveCommand"/>.</summary>
internal sealed class DraftArchiveCommandHandler(IPostRepository posts, TimeProvider time)
    : ICommandHandler<DraftArchiveCommand, AppResult<DraftModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<DraftModel>> HandleAsync(DraftArchiveCommand request, CancellationToken ct)
    {
        var draft = await posts.ArchiveDraftAsync(request.Id, time.GetUtcNow(), ct);

        return AppResult<DraftModel>.Ok(draft);
    }
}
