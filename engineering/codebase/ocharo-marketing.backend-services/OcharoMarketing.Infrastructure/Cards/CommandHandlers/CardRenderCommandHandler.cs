using OcharoMarketing.Application.Cards.Commands;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Domain.Core.Enums;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Cards.CommandHandlers;

/// <summary>Handles <see cref="CardRenderCommand"/>.</summary>
internal sealed class CardRenderCommandHandler(
    ICardService cards,
    IGenerationJobRepository jobs,
    IWriteOperationRepository operations)
    : ICommandHandler<CardRenderCommand, AppResult<GenerationJobModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<GenerationJobModel>> HandleAsync(CardRenderCommand request, CancellationToken ct)
    {
        var id = await operations.RunAsync(
            request.WriteOperation,
            WriteOperationType.CardRender,
            request.Input,
            async token => (await cards.QueueRenderAsync(request.Input, request.Requester, token)).Id,
            ct);

        return AppResult<GenerationJobModel>.Ok(await jobs.GetJobAsync(id, ct));
    }
}
