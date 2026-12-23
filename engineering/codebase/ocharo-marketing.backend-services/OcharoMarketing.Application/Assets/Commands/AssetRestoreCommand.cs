using OcharoMarketing.Application.Assets.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Assets.Commands;

/// <summary>Represents a command to return an archived asset to the list.</summary>
public sealed record AssetRestoreCommand : ICommand<AppResult<AssetModel>>
{
    /// <summary>Gets the asset.</summary>
    public required string Id { get; init; }
}
