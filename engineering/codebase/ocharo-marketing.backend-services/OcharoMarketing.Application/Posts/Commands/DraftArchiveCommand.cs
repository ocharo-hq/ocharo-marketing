using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Posts.Commands;

/// <summary>Represents a command to take a draft off the list without deleting it.</summary>
public sealed record DraftArchiveCommand : ICommand<AppResult<DraftModel>>
{
    /// <summary>Gets the draft.</summary>
    public required string Id { get; init; }
}
