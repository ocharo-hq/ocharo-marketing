using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Assets.Commands;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Infrastructure.Assets.Services;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoMarketing.Infrastructure.Assets.CommandHandlers;

/// <summary>Handles <see cref="AssetDeleteCommand"/>.</summary>
/// <remarks>A WoD Files file stays: another asset with the same bytes shares its one reference.</remarks>
internal sealed partial class AssetDeleteCommandHandler(
    IAssetRepository assets,
    IBlobRepository blobs,
    ILogger<AssetDeleteCommandHandler> logger)
    : ICommandHandler<AssetDeleteCommand, AppResult<Unit>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<Unit>> HandleAsync(AssetDeleteCommand request, CancellationToken ct)
    {
        var deleted = await assets.DeleteAssetAsync(request.Id, ct);
        var sha256 = MarketingJson.Read<AssetModel>(deleted.Json).Sha256;
        if (!string.IsNullOrEmpty(deleted.BlobPath)) await DeleteBlobAsync(deleted.BlobPath);
        await DeleteBlobAsync(AssetPreviews.PathOf(sha256));

        return AppResult<Unit>.Ok(Unit.Value);
    }

    /// <summary>Deletes a local blob; the asset is gone already, so a failure is only logged.</summary>
    private async Task DeleteBlobAsync(string path)
    {
        try
        {
            await blobs.DeleteAsync(path, CancellationToken.None);
        }
        catch (IOException exception)
        {
            LogBlobLeft(exception, path);
        }
    }

    [LoggerMessage(EventId = 2605, Level = LogLevel.Warning,
        Message = "The blob {Path} of a deleted asset stays on disk")]
    private partial void LogBlobLeft(Exception exception, string path);
}
