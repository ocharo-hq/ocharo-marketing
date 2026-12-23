using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Api.Cards.Models;

/// <summary>Represents the card composition requested for preview or rendering.</summary>
public sealed record ComposeCardApiRequest
{
    /// <summary>Gets the id the client gave a render; a preview needs none.</summary>
    public Guid? OperationId { get; init; }
    public required string ProductId { get; init; }
    public required string PresetId { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public LocaleType Locale { get; init; } = LocaleType.En;
    public string? FabricAssetId { get; init; }
    public double? Scale { get; init; }
    public double? OffsetX { get; init; }
    public double? OffsetY { get; init; }
}
