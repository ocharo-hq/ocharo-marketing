using OcharoMarketing.Application.Automation.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Automation.Queries;

/// <summary>Represents a query for the last unattended automation passes.</summary>
public sealed record AutomationRunGetQuery : IQuery<AppResult<AutomationRunModel>>
{
}
