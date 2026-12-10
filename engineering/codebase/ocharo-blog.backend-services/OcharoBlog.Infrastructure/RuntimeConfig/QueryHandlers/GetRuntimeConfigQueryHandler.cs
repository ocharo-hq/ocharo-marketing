using OcharoBlog.Application.RuntimeConfig.Queries;
using OcharoBlog.Infrastructure.RuntimeConfig.Settings;
using WoW.Two.Sdk.Beta.Be.Mediator.Cqrs;
using WoW.Two.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.RuntimeConfig.QueryHandlers;

/// <inheritdoc />
public sealed class GetRuntimeConfigQueryHandler(OcharoAppsSettings apps)
    : IQueryHandler<GetRuntimeConfigQuery, AppResult<IReadOnlyDictionary<string, string>>>
{
    /// <inheritdoc />
    public ValueTask<AppResult<IReadOnlyDictionary<string, string>>> HandleAsync(GetRuntimeConfigQuery query, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(AppResult<IReadOnlyDictionary<string, string>>.Ok(apps.ToRuntimeConfig()));
    }
}
