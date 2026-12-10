using OcharoMarketing.Application.Cards.Commands;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Queries;
using OcharoMarketing.Application.Generations.Models;

namespace OcharoMarketing.Api.Cards.Models;

/// <summary>Represents the card composition requested for preview or rendering.</summary>
public sealed record ComposeCardApiRequest
{
    public required string ProductId { get; init; }
    public required string PresetId { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public string Locale { get; init; } = "en";
    public string? FabricAssetId { get; init; }
    public double? Scale { get; init; }
    public double? OffsetX { get; init; }
    public double? OffsetY { get; init; }
}

/// <summary>Maps a card body to the requested preview or render.</summary>
internal static class ComposeCardApiRequestExtensions
{
    internal static CardPreviewGetQuery ToQuery(this ComposeCardApiRequest request)
    {
        return new CardPreviewGetQuery { Input = ToInput(request) };
    }

    internal static CardRenderCommand ToCommand(this ComposeCardApiRequest request, JobRequester? requester)
    {
        return new CardRenderCommand { Input = ToInput(request), Requester = requester };
    }

    private static CardInput ToInput(ComposeCardApiRequest request)
    {
        return new CardInput(request.ProductId, request.PresetId, request.Title, request.Subtitle ?? string.Empty,
            request.Locale, request.FabricAssetId, request.Scale ?? 1, request.OffsetX ?? 0, request.OffsetY ?? 0);
    }
}
