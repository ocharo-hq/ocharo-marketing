using OcharoMarketing.Application.Scanning.Models;

namespace OcharoMarketing.Application.Scanning.Services;

/// <summary>Coordinates source-bound suggestions and explicit human review.</summary>
public interface ISourceAnalysisService
{
    Task<IReadOnlyList<SourceAnalysisModel>> ListAsync(CancellationToken ct);
    Task<SourceAnalysisModel> AnalyzeAsync(SourceAnalysisInput input, CancellationToken ct);
    Task<SourceAnalysisModel> ReviewAsync(string id, SourceReviewInput input, CancellationToken ct);

    /// <summary>Marks unknown each analysis a stopped server left pending, and returns their count.</summary>
    /// <param name="ct">Cancels the write.</param>
    Task<int> ExpireInterruptedAsync(CancellationToken ct);
}
