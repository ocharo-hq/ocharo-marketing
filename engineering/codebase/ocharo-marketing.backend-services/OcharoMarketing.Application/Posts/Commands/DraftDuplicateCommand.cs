using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Posts.Commands;

/// <summary>Represents a command to create a new draft from another one's current revision.</summary>
public sealed record DraftDuplicateCommand : ICommand<AppResult<DraftModel>>
{
    /// <summary>Gets the draft to copy.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name the client gave this write; a repeat gets the first result.</summary>
    public required WriteOperationModel WriteOperation { get; init; }
}
