using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Cards.Models;

/// <summary>Carries what a card is drawn from: the product, the preset, the texts and the fabric.</summary>
public sealed record CardInput(
    string ProductId,
    string PresetId,
    string Title,
    string Subtitle,
    LocaleType Locale,
    string? FabricAssetId,
    double Scale,
    double OffsetX,
    double OffsetY);
