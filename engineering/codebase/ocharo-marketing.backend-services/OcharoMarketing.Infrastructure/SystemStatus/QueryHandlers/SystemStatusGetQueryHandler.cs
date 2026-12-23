using OcharoMarketing.Application.SystemStatus.Models;
using OcharoMarketing.Application.SystemStatus.Queries;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.SystemStatus.QueryHandlers;

/// <inheritdoc />
public sealed class SystemStatusGetQueryHandler : IQueryHandler<SystemStatusGetQuery, AppResult<ServiceStatus>>
{
    /// <inheritdoc />
    public ValueTask<AppResult<ServiceStatus>> HandleAsync(
        SystemStatusGetQuery query, CancellationToken cancellationToken)
    {
        var status = new ServiceStatus("OcharoMarketing", "healthy", query.Version);

        return ValueTask.FromResult(AppResult<ServiceStatus>.Ok(status));
    }
}
