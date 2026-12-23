using OcharoMarketing.Application.Assets.Commands;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Assets.CommandHandlers;

/// <summary>Handles <see cref="AssetArchiveCommand"/>.</summary>
internal sealed class AssetArchiveCommandHandler(IAssetRepository assets, TimeProvider time)
    : ICommandHandler<AssetArchiveCommand, AppResult<AssetModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<AssetModel>> HandleAsync(AssetArchiveCommand request, CancellationToken ct)
    {
        var asset = await assets.ArchiveAssetAsync(request.Id, time.GetUtcNow(), ct);

        return AppResult<AssetModel>.Ok(asset);
    }
}
