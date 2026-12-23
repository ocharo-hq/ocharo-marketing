using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Queries;
using OcharoMarketing.Application.Cards.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Cards.QueryHandlers;

/// <summary>Handles <see cref="CardPreviewGetQuery"/>.</summary>
internal sealed class CardPreviewGetQueryHandler(ICardService cards)
    : IQueryHandler<CardPreviewGetQuery, AppResult<CardPreview>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<CardPreview>> HandleAsync(CardPreviewGetQuery request, CancellationToken ct)
    {
        var data = await cards.PreviewAsync(request.Input, ct);

        return AppResult<CardPreview>.Ok(data);
    }
}
