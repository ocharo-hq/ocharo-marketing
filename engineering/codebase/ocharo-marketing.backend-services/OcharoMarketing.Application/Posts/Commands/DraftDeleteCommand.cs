using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Posts.Commands;

/// <summary>Represents a command to delete a draft with its revisions.</summary>
public sealed record DraftDeleteCommand : ICommand<AppResult<Unit>>
{
    /// <summary>Gets the draft.</summary>
    public required string Id { get; init; }
}
