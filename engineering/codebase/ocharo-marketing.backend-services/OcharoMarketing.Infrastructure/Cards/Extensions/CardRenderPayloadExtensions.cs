using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Infrastructure.Cards.Services;

namespace OcharoMarketing.Infrastructure.Cards.Extensions;

/// <summary>Extends a queued card's payload with the document it renders.</summary>
internal static class CardRenderPayloadExtensions
{
    /// <summary>Builds the card's document from the images it was queued with.</summary>
    /// <param name="payload">The queued card.</param>
    /// <param name="cards">The composer.</param>
    /// <param name="assets">The asset store.</param>
    /// <param name="ct">Cancels the reads.</param>
    /// <exception cref="CardCompositionException">An image changed, or the card cannot be drawn.</exception>
    internal static async Task<string> ToHtmlAsync(
        this CardRenderPayload payload,
        ICardRenderingService cards,
        IAssetService assets,
        CancellationToken ct)
    {
        if (payload.Html is { } html)
            return html;

        var recipe = payload.Recipe
            ?? throw new CardCompositionException("This card has nothing to draw. Render it again.");
        var hero = await ReadAsync(assets, recipe.Hero, ct);
        var fabric = recipe.Fabric is { } source ? await ReadAsync(assets, source, ct) : null;
        var composition = new CardCompositionInput(
            recipe.ProductId,
            payload.PresetId,
            recipe.Title,
            recipe.Subtitle,
            recipe.Locale,
            hero,
            fabric,
            recipe.Scale,
            recipe.OffsetX,
            recipe.OffsetY);

        return cards.Compose(composition).Html;
    }

    private static async Task<CardImage> ReadAsync(
        IAssetService assets,
        CardSourceImageModel source,
        CancellationToken ct)
    {
        var stored = await assets.ReadAsync(source.AssetId, ct);
        if (!string.Equals(stored.Asset.Sha256, source.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new CardCompositionException("A source image changed after this card was queued. Render it again.");

        return new CardImage(stored.Bytes, stored.Asset.ContentType);
    }
}
