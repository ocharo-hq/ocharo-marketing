using OcharoMarketing.Application.Scanning.Commands;
using OcharoMarketing.Application.Scanning.Models;
using OcharoMarketing.Application.Scanning.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Scanning.CommandHandlers;

/// <summary>Handles <see cref="SourceAnalysisCreateCommand"/>.</summary>
internal sealed class SourceAnalysisCreateCommandHandler(ISourceAnalysisService analyses)
    : ICommandHandler<SourceAnalysisCreateCommand, AppResult<SourceAnalysisModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<SourceAnalysisModel>> HandleAsync(
        SourceAnalysisCreateCommand request,
        CancellationToken ct)
    {
        var data = await analyses.AnalyzeAsync(request.Input, ct);

        return AppResult<SourceAnalysisModel>.Ok(data);
    }
}
