using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Core.Queries;
using OcharoMarketing.Application.Core.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Core.QueryHandlers;

/// <summary>Handles <see cref="PendingJobGetAllQuery"/>.</summary>
internal sealed class PendingJobGetAllQueryHandler(IMarketingRepository repository)
    : IQueryHandler<PendingJobGetAllQuery, AppResult<IReadOnlyList<PendingJobModel>>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<IReadOnlyList<PendingJobModel>>> HandleAsync(
        PendingJobGetAllQuery request,
        CancellationToken ct)
    {
        var jobs = await repository.GetPendingJobsAsync(ct);

        return AppResult<IReadOnlyList<PendingJobModel>>.Ok(jobs);
    }
}
