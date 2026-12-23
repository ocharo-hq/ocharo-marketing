using OcharoMarketing.Application.Cards.Commands;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Cards.Queries;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Api.Cards.Models;
using OcharoMarketing.Application.Core.Models;

namespace OcharoMarketing.Api.Cards.Extensions;

/// <summary>Maps a card body to the requested preview or render.</summary>
internal static class ComposeCardApiRequestExtensions
{
    internal static CardPreviewGetQuery ToQuery(this ComposeCardApiRequest request)
    {
        return new CardPreviewGetQuery { Input = ToInput(request) };
    }

    internal static CardRenderCommand ToCommand(
        this ComposeCardApiRequest request, WriteOperationModel operation, JobRequester? requester)
    {
        return new CardRenderCommand { Input = ToInput(request), WriteOperation = operation, Requester = requester };
    }

    private static CardInput ToInput(ComposeCardApiRequest request)
    {
        return new CardInput(request.ProductId, request.PresetId, request.Title, request.Subtitle ?? string.Empty,
            request.Locale, request.FabricAssetId, request.Scale ?? 1, request.OffsetX ?? 0, request.OffsetY ?? 0);
    }
}
