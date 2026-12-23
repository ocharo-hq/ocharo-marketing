using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Infrastructure.Products.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Cards.Services;

/// <summary>Provides card previews and queued renders from a product's stored images.</summary>
public sealed class CardService(
    IProductRepository products,
    IGenerationJobRepository jobs,
    IAssetService assets,
    ICardRenderingService cards,
    TimeProvider time) : ICardService
{
    /// <inheritdoc />
    public async Task<CardPreview> PreviewAsync(CardInput input, CancellationToken ct)
    {
        var (hero, fabric) = await ReadImagesAsync(input, ct);

        return Compose(input, hero, fabric);
    }

    /// <inheritdoc />
    public async Task<GenerationJobModel> QueueRenderAsync(
        CardInput input,
        JobRequester? requestedBy,
        CancellationToken ct)
    {
        await ProductRules.FindListedAsync(products, input.ProductId, ct);
        var (hero, fabric) = await ReadImagesAsync(input, ct);
        // Composing refuses a card that cannot be drawn before anything is queued.
        Compose(input, hero, fabric);

        var job = new GenerationJobModel(
            Guid.NewGuid().ToString("N"),
            GenerationJobType.Card,
            "local",
            input.Title,
            input.ProductId,
            GenerationJobStatus.Queued,
            time.GetUtcNow(),
            [],
            null);
        var recipe = new CardRenderRecipeModel(
            input.ProductId,
            input.Title,
            input.Subtitle,
            input.Locale,
            Source(hero),
            fabric is null ? null : Source(fabric),
            input.Scale,
            input.OffsetX,
            input.OffsetY);
        await jobs.EnqueueAsync(
            job,
            MarketingJson.Write(new CardRenderPayload(null, input.PresetId, recipe)),
            requestedBy,
            ct);

        return job;
    }

    private async Task<(PrivateAssetContent Hero, PrivateAssetContent? Fabric)> ReadImagesAsync(
        CardInput input,
        CancellationToken ct)
    {
        var product = await products.FindProductAsync(input.ProductId, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Product not found."));
        var hero = await assets.ReadAsync(product.HeroAssetId, ct);
        var fabric = input.FabricAssetId is null ? null : await assets.ReadAsync(input.FabricAssetId, ct);

        return (hero, fabric);
    }

    private CardPreview Compose(CardInput input, PrivateAssetContent hero, PrivateAssetContent? fabric) =>
        cards.Compose(new CardCompositionInput(
            input.ProductId,
            input.PresetId,
            input.Title,
            input.Subtitle,
            input.Locale,
            Image(hero),
            fabric is null ? null : Image(fabric),
            input.Scale,
            input.OffsetX,
            input.OffsetY));

    private static CardImage Image(PrivateAssetContent content) => new(content.Bytes, content.Asset.ContentType);

    private static CardSourceImageModel Source(PrivateAssetContent content) =>
        new(content.Asset.Id, content.Asset.Sha256);
}
