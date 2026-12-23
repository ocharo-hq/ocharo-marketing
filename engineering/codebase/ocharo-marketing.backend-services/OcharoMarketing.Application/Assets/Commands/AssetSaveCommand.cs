using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Core.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Assets.Commands;

/// <summary>Represents a command that stores an uploaded image as an immutable asset.</summary>
public sealed record AssetSaveCommand : ICommand<AppResult<AssetModel>>
{
    /// <summary>Gets the uploaded bytes.</summary>
    public required byte[] Bytes { get; init; }

    /// <summary>Gets the uploaded file's name.</summary>
    public required string FileName { get; init; }

    /// <summary>Gets where the image came from.</summary>
    public required string Provenance { get; init; }

    /// <summary>Gets the asset's role: a reference, a product image, a card.</summary>
    public required string Role { get; init; }

    /// <summary>Gets the name the client gave this write; a repeat gets the first result.</summary>
    public required WriteOperationModel WriteOperation { get; init; }
}
