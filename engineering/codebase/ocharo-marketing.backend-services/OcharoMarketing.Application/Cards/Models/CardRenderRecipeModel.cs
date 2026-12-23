using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Cards.Models;

/// <summary>Represents everything a queued card is drawn from, apart from its preset.</summary>
/// <param name="ProductId">The product shown.</param>
/// <param name="Title">The card's title.</param>
/// <param name="Subtitle">The supporting text, which may be empty.</param>
/// <param name="Locale">The copy's language.</param>
/// <param name="Hero">The garment image.</param>
/// <param name="Fabric">The fabric image; none for a preset without one.</param>
/// <param name="Scale">The garment scale.</param>
/// <param name="OffsetX">The sideways offset, as a share of the card's width.</param>
/// <param name="OffsetY">The vertical offset, as a share of the card's height.</param>
public sealed record CardRenderRecipeModel(
    string ProductId,
    string Title,
    string Subtitle,
    LocaleType Locale,
    CardSourceImageModel Hero,
    CardSourceImageModel? Fabric,
    double Scale,
    double OffsetX,
    double OffsetY);
