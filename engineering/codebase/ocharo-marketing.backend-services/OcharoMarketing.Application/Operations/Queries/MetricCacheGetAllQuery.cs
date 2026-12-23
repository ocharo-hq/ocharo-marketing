using OcharoMarketing.Application.Deliveries.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Operations.Queries;

/// <summary>Represents a query for the saved metrics of every recent plan that went out, latest first.</summary>
public sealed record MetricCacheGetAllQuery : IQuery<AppResult<IReadOnlyList<MetricCacheModel>>>
{
}
