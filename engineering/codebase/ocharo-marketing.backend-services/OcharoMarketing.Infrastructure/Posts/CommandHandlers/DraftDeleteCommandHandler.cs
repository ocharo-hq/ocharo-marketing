using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Infrastructure.Assets.Services;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="DraftDeleteCommand"/>: deletes the draft, then its local export ZIPs.</summary>
/// <remarks>A Studio export imported again takes the same draft id, so an old ZIP must not answer for it.</remarks>
internal sealed partial class DraftDeleteCommandHandler(
    IPostRepository posts,
    IBlobRepository blobs,
    ILogger<DraftDeleteCommandHandler> logger)
    : ICommandHandler<DraftDeleteCommand, AppResult<Unit>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<Unit>> HandleAsync(DraftDeleteCommand request, CancellationToken ct)
    {
        await posts.DeleteDraftAsync(request.Id, ct);
        await DeleteExportsAsync(request.Id);

        return AppResult<Unit>.Ok(Unit.Value);
    }

    /// <summary>Deletes the draft's local ZIPs; the draft is gone already, so a failure is only logged.</summary>
    private async Task DeleteExportsAsync(string draftId)
    {
        try
        {
            var paths = new List<string>();
            await foreach (var blob in blobs.ListAsync(DraftExports.LocalPrefixOf(draftId), CancellationToken.None))
                paths.Add(blob.Path);
            foreach (var path in paths)
                await blobs.DeleteAsync(path, CancellationToken.None);
        }
        catch (IOException exception)
        {
            LogExportsLeft(exception, draftId);
        }
    }

    [LoggerMessage(EventId = 2611, Level = LogLevel.Warning,
        Message = "The local exports of deleted draft {DraftId} stay on disk")]
    private partial void LogExportsLeft(Exception exception, string draftId);
}
