using OcharoMarketing.Application.Scanning;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Scanning.Queries;

/// <summary>Represents a query for every saved source analysis.</summary>
public sealed record SourceAnalysesGetQuery : IQuery<AppResult<IReadOnlyList<SourceAnalysisModel>>>
{
}
