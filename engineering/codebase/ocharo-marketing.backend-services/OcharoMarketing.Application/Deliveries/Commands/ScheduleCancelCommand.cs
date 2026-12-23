using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Deliveries.Commands;

/// <summary>Represents a command that cancels a plan, and its publication while none has been dispatched.</summary>
public sealed record ScheduleCancelCommand : ICommand<AppResult<ScheduleModel>>
{
    /// <summary>Gets the plan.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the time the person saw; a plan that stands elsewhere is refused.</summary>
    public required DateTimeOffset ExpectedScheduledAt { get; init; }
}
