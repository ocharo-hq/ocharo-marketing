using OcharoMarketing.Application.Assets.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Assets.Commands;

/// <summary>Represents a command to take an asset off the list without deleting it.</summary>
public sealed record AssetArchiveCommand : ICommand<AppResult<AssetModel>>
{
    /// <summary>Gets the asset.</summary>
    public required string Id { get; init; }
}
