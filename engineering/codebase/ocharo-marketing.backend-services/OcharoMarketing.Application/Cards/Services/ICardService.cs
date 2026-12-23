using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Generations.Models;

namespace OcharoMarketing.Application.Cards.Services;

/// <summary>Defines card previews and queued card renders for a product.</summary>
public interface ICardService
{
    /// <summary>Composes the card a render would draw.</summary>
    /// <param name="input">The product, preset, copy and framing.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<CardPreview> PreviewAsync(CardInput input, CancellationToken cancellationToken);

    /// <summary>Queues a card's render, refusing one that cannot be drawn.</summary>
    /// <param name="input">The product, preset, copy and framing.</param>
    /// <param name="requestedBy">The signed-in person who asked; none for the service itself.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task<GenerationJobModel> QueueRenderAsync(
        CardInput input,
        JobRequester? requestedBy,
        CancellationToken cancellationToken);
}
