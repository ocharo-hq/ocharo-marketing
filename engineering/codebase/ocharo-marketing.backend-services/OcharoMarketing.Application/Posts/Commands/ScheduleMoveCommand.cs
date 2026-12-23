using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Posts.Commands;

/// <summary>Represents a command to move a plan nothing was sent for to another time.</summary>
public sealed record ScheduleMoveCommand : ICommand<AppResult<ScheduleModel>>
{
    /// <summary>Gets the plan.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the time the person saw; a plan that stands elsewhere is refused.</summary>
    public required DateTimeOffset ExpectedScheduledAt { get; init; }

    /// <summary>Gets the new time.</summary>
    public required DateTimeOffset ScheduledAt { get; init; }
}
