using OcharoMarketing.Application.Operations.Models;
using OcharoMarketing.Application.Operations.Queries;
using OcharoMarketing.Infrastructure.Operations.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Operations.QueryHandlers;

/// <summary>Handles <see cref="ChannelStrategyGetAllQuery"/>.</summary>
internal sealed class ChannelStrategyGetAllQueryHandler(OperationsService operations)
    : IQueryHandler<ChannelStrategyGetAllQuery, AppResult<ChannelStrategyModel[]>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<ChannelStrategyModel[]>> HandleAsync(
        ChannelStrategyGetAllQuery request,
        CancellationToken ct)
    {
        var data = await operations.ChannelsAsync(ct);

        return AppResult<ChannelStrategyModel[]>.Ok(data);
    }
}
