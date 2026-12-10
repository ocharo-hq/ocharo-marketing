namespace OcharoMarketing.Application.Cards.Models;

/// <summary>Represents Card data for the local marketing workflow.</summary>
public sealed record CardInput(
    string ProductId,
    string PresetId,
    string Title,
    string Subtitle,
    string Locale,
    string? FabricAssetId,
    double Scale,
    double OffsetX,
    double OffsetY);
