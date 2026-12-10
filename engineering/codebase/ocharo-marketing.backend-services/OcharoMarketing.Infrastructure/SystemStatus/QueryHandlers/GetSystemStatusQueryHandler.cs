using OcharoMarketing.Application.SystemStatus.Models;
using OcharoMarketing.Application.SystemStatus.Queries;
using WoW.Two.Sdk.Beta.Be.Mediator.Cqrs;
using WoW.Two.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.SystemStatus.QueryHandlers;

/// <inheritdoc />
public sealed class GetSystemStatusQueryHandler : IQueryHandler<GetSystemStatusQuery, AppResult<ServiceStatus>>
{
    /// <inheritdoc />
    public ValueTask<AppResult<ServiceStatus>> HandleAsync(GetSystemStatusQuery query, CancellationToken cancellationToken)
    {
        var status = new ServiceStatus("OcharoMarketing", "healthy", query.Version);

        return ValueTask.FromResult(AppResult<ServiceStatus>.Ok(status));
    }
}
