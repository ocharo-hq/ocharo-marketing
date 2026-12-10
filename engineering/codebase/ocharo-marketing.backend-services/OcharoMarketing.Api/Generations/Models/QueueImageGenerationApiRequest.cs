using OcharoMarketing.Application.Generations.Commands;
using OcharoMarketing.Application.Generations.Models;

namespace OcharoMarketing.Api.Generations.Models;

/// <summary>Represents the body of an image generation request.</summary>
public sealed record QueueImageGenerationApiRequest
{
    public required string Provider { get; init; }
    public required string Prompt { get; init; }
    public string? ProductId { get; init; }
    public string[]? ReferenceAssetIds { get; init; }
    public string? Model { get; init; }
}

/// <summary>Maps an image generation body to its queue command.</summary>
internal static class QueueImageGenerationApiRequestExtensions
{
    internal static GenerationJobQueueCommand ToCommand(this QueueImageGenerationApiRequest request, JobRequester? requester)
    {
        return new GenerationJobQueueCommand
        {
            Input = new ImageGenerationInput(request.Provider, request.Prompt, request.ReferenceAssetIds ?? [],
                request.ProductId, request.Model),
            Requester = requester,
        };
    }
}
