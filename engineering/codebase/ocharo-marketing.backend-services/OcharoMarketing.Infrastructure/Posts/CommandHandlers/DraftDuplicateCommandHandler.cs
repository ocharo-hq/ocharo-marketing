using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Posts.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="DraftDuplicateCommand"/>, and answers with the channel limits the copy breaks.</summary>
internal sealed class DraftDuplicateCommandHandler(MarketingService posts, IWriteOperationRepository operations)
    : ICommandHandler<DraftDuplicateCommand, AppResult<DraftModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<DraftModel>> HandleAsync(DraftDuplicateCommand request, CancellationToken ct)
    {
        var draft = await operations.RunAsync(
            request.WriteOperation,
            WriteOperationType.DraftDuplicate,
            request.Id,
            token => posts.DuplicateAsync(request.Id, token),
            ct);

        return AppResult<DraftModel>.Ok(await posts.ExplainLimitsAsync(draft, ct));
    }
}
