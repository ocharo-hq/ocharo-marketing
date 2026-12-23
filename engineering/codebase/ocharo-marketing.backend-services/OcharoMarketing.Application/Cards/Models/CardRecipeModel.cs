namespace OcharoMarketing.Application.Cards.Models;

/// <summary>Preserves the editable card composition with its draft revision; the post's title heads the card.</summary>
public sealed record CardRecipeModel(
    string Subtitle,
    string? FabricAssetId,
    double Scale = 1,
    double OffsetX = 0,
    double OffsetY = 0,
    string[]? BoundMediaIds = null);
