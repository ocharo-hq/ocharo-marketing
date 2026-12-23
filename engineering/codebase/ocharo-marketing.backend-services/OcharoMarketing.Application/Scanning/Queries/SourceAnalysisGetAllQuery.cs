using OcharoMarketing.Application.Scanning.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Scanning.Queries;

/// <summary>Represents a query for every saved source analysis.</summary>
public sealed record SourceAnalysisGetAllQuery : IQuery<AppResult<IReadOnlyList<SourceAnalysisModel>>>
{
}
