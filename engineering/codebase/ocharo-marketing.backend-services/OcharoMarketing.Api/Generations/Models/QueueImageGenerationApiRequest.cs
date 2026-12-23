namespace OcharoMarketing.Api.Generations.Models;

/// <summary>Represents the body of an image generation request.</summary>
public sealed record QueueImageGenerationApiRequest
{
    public required Guid OperationId { get; init; }
    public required string Provider { get; init; }
    public required string Prompt { get; init; }
    public string? ProductId { get; init; }
    public string[]? ReferenceAssetIds { get; init; }
    public string? Model { get; init; }
}
