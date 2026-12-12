using OcharoMarketing.Application.Automation.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Automation.Commands;

/// <summary>Represents a command that syncs products from Ocharo Catalogue now.</summary>
public sealed record CatalogueSyncCommand : ICommand<AppResult<CatalogueSyncReport>>
{
}
