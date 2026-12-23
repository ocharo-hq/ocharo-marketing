using OcharoMarketing.Application.Cards.Brokers;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Queries;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Cards.QueryHandlers;

/// <summary>Handles <see cref="CardRendererStatusGetQuery"/>.</summary>
internal sealed class CardRendererStatusGetQueryHandler(IDocumentRenderingBroker renderer)
    : IQueryHandler<CardRendererStatusGetQuery, AppResult<CardRendererStatusModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<CardRendererStatusModel>> HandleAsync(
        CardRendererStatusGetQuery request,
        CancellationToken ct)
    {
        var reason = await renderer.FindUnavailableReasonAsync(ct);

        return AppResult<CardRendererStatusModel>.Ok(new CardRendererStatusModel(reason is null, reason));
    }
}
