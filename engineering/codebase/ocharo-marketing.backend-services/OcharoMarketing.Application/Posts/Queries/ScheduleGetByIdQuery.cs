using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Posts.Queries;

/// <summary>Represents a query for one plan, in the shape the list shows it.</summary>
public sealed record ScheduleGetByIdQuery : IQuery<AppResult<ScheduleModel>>
{
    /// <summary>Gets the plan.</summary>
    public required string Id { get; init; }
}
