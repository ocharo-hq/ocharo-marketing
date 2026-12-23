using OcharoMarketing.Application.Assets.Commands;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Assets.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Assets.CommandHandlers;

/// <summary>Handles <see cref="AssetSaveCommand"/>.</summary>
internal sealed class AssetSaveCommandHandler(IAssetService assets, IWriteOperationRepository operations)
    : ICommandHandler<AssetSaveCommand, AppResult<AssetModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<AssetModel>> HandleAsync(AssetSaveCommand request, CancellationToken ct)
    {
        var asset = await operations.RunAsync(
            request.WriteOperation,
            WriteOperationType.AssetUpload,
            new { Sha256 = AssetRules.Hash(request.Bytes), request.FileName, request.Provenance, request.Role },
            token => assets.SaveAsync(request.Bytes, request.FileName, request.Provenance, request.Role, token),
            ct);

        return AppResult<AssetModel>.Ok(asset);
    }
}
