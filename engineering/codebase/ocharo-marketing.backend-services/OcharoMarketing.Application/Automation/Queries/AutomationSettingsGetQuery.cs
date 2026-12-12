using OcharoMarketing.Application.Automation.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Automation.Queries;

/// <summary>Represents a query for the posting rhythm and draft rules.</summary>
public sealed record AutomationSettingsGetQuery : IQuery<AppResult<AutomationSettingsModel>>
{
}
