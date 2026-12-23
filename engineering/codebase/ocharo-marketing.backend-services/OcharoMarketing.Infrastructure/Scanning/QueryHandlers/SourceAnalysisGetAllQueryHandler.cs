using OcharoMarketing.Application.Scanning.Models;
using OcharoMarketing.Application.Scanning.Queries;
using OcharoMarketing.Application.Scanning.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Scanning.QueryHandlers;

/// <summary>Handles <see cref="SourceAnalysisGetAllQuery"/>.</summary>
internal sealed class SourceAnalysisGetAllQueryHandler(ISourceAnalysisService analyses)
    : IQueryHandler<SourceAnalysisGetAllQuery, AppResult<IReadOnlyList<SourceAnalysisModel>>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<IReadOnlyList<SourceAnalysisModel>>> HandleAsync(
        SourceAnalysisGetAllQuery request,
        CancellationToken ct)
    {
        var data = await analyses.ListAsync(ct);

        return AppResult<IReadOnlyList<SourceAnalysisModel>>.Ok(data);
    }
}
