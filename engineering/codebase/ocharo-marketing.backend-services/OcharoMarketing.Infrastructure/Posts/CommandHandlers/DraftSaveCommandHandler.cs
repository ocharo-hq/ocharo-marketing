using OcharoMarketing.Application.Core.Models;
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
            ? await CreateAsync(operation, request.Input, ct)
            : await posts.SaveDraftAsync(request.Id, request.Input, ct);

        return AppResult<DraftModel>.Ok(await posts.ExplainLimitsAsync(draft, ct));
    }

    private async Task<DraftModel> CreateAsync(WriteOperationModel operation, DraftInput input, CancellationToken ct)
    {
        var id = await operations.RunAsync(
            operation,
            WriteOperationType.DraftCreate,
            input,
            async token => (await posts.SaveDraftAsync(null, input, token)).Id,
            ct);
        return (await posts.GetCreatedAsync([id], ct))[0];
    }
}
