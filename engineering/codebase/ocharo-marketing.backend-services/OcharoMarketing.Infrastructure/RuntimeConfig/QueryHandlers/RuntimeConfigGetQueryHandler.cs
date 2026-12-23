using OcharoMarketing.Application.RuntimeConfig.Models;
using OcharoMarketing.Application.RuntimeConfig.Queries;
using OcharoMarketing.Infrastructure.RuntimeConfig.Settings;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.RuntimeConfig.QueryHandlers;

/// <inheritdoc />
public sealed class RuntimeConfigGetQueryHandler(OcharoAppsSettings apps)
    : IQueryHandler<RuntimeConfigGetQuery, AppResult<PublicRuntimeConfig>>
{
    /// <inheritdoc />
    public ValueTask<AppResult<PublicRuntimeConfig>> HandleAsync(
        RuntimeConfigGetQuery query, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(AppResult<PublicRuntimeConfig>.Ok(apps.ToRuntimeConfig()));
    }
}
