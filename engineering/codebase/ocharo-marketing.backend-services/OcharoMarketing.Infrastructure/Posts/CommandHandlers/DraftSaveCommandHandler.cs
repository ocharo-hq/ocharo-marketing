using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Posts.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="DraftSaveCommand"/>, and answers with the channel limits the draft breaks.</summary>
internal sealed class DraftSaveCommandHandler(MarketingService posts, IWriteOperationRepository operations)
    : ICommandHandler<DraftSaveCommand, AppResult<DraftModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<DraftModel>> HandleAsync(DraftSaveCommand request, CancellationToken ct)
    {
        var draft = request.WriteOperation is { } operation
            ? await operations.RunAsync(
                operation,
                WriteOperationType.DraftCreate,
                request.Input,
                token => posts.SaveDraftAsync(request.Id, request.Input, token),
                ct)
            : await posts.SaveDraftAsync(request.Id, request.Input, ct);

        return AppResult<DraftModel>.Ok(await posts.ExplainLimitsAsync(draft, ct));
    }
}
