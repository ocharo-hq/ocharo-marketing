using OcharoMarketing.Application.Operations.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Operations.Queries;

/// <summary>Represents a query for every channel's strategy.</summary>
public sealed record ChannelStrategyGetAllQuery : IQuery<AppResult<ChannelStrategyModel[]>>
{
}
