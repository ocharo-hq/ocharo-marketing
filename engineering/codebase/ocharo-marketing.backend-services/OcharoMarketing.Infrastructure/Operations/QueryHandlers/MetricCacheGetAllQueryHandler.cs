using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Operations.Constants;
using OcharoMarketing.Application.Operations.Queries;
using OcharoMarketing.Application.Operations.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Operations.QueryHandlers;

/// <summary>Handles <see cref="MetricCacheGetAllQuery"/>.</summary>
internal sealed class MetricCacheGetAllQueryHandler(IOperationsRepository operations)
    : IQueryHandler<MetricCacheGetAllQuery, AppResult<IReadOnlyList<MetricCacheModel>>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<IReadOnlyList<MetricCacheModel>>> HandleAsync(
        MetricCacheGetAllQuery request,
        CancellationToken ct)
    {
        var metrics = await operations.GetMetricsAsync(
            OverviewConstants.MaximumMetricPlans,
            OverviewConstants.MaximumMetricHistory,
            ct);

        return AppResult<IReadOnlyList<MetricCacheModel>>.Ok(metrics);
    }
}
