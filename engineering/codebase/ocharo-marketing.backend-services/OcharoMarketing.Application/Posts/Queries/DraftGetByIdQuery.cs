using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Posts.Queries;

/// <summary>Represents a query for one draft with the channel limits it breaks.</summary>
public sealed record DraftGetByIdQuery : IQuery<AppResult<DraftModel>>
{
    /// <summary>Gets the draft.</summary>
    public required string Id { get; init; }
}
