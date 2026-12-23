using OcharoMarketing.Application.Generations.Commands;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Api.Generations.Models;
using OcharoMarketing.Application.Core.Models;

namespace OcharoMarketing.Api.Generations.Extensions;

/// <summary>Maps an image generation body to its queue command.</summary>
internal static class QueueImageGenerationApiRequestExtensions
{
    internal static GenerationJobQueueCommand ToCommand(
        this QueueImageGenerationApiRequest request, WriteOperationModel operation, JobRequester? requester)
    {
        return new GenerationJobQueueCommand
        {
            Input = new ImageGenerationInput(request.Provider, request.Prompt, request.ReferenceAssetIds ?? [],
                request.ProductId, request.Model),
            WriteOperation = operation,
            Requester = requester,
        };
    }
}
