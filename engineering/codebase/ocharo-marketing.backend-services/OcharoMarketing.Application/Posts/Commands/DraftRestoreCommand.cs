using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Posts.Commands;

/// <summary>Represents a command to return an archived draft to the list.</summary>
public sealed record DraftRestoreCommand : ICommand<AppResult<DraftModel>>
{
    /// <summary>Gets the draft.</summary>
    public required string Id { get; init; }
}
