using OcharoMarketing.Application.Automation.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Automation.Queries;

/// <summary>Represents a query for the published Ocharo Blog stories.</summary>
public sealed record BlogStoryGetAllQuery : IQuery<AppResult<BlogStoryModel[]>>
{
}
