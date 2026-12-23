using OcharoMarketing.Application.Assets.Commands;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Assets.CommandHandlers;

/// <summary>Handles <see cref="AssetRestoreCommand"/>.</summary>
internal sealed class AssetRestoreCommandHandler(IAssetRepository assets)
    : ICommandHandler<AssetRestoreCommand, AppResult<AssetModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<AssetModel>> HandleAsync(AssetRestoreCommand request, CancellationToken ct)
    {
        var asset = await assets.RestoreAssetAsync(request.Id, ct);

        return AppResult<AssetModel>.Ok(asset);
    }
}
