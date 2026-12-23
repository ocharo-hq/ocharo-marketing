using OcharoMarketing.Application.Assets.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Assets.Queries;

/// <summary>Represents a query for an asset's small picture.</summary>
public sealed record AssetPreviewGetQuery : IQuery<AppResult<AssetPreviewModel>>
{
    /// <summary>Gets the asset.</summary>
    public required string Id { get; init; }
}
