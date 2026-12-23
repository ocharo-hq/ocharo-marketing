using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Assets.Commands;

/// <summary>Represents a command to delete an asset nothing uses.</summary>
public sealed record AssetDeleteCommand : ICommand<AppResult<Unit>>
{
    /// <summary>Gets the asset.</summary>
    public required string Id { get; init; }
}
