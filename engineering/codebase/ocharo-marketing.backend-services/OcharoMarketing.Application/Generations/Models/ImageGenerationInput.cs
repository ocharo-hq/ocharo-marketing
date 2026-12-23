namespace OcharoMarketing.Application.Generations.Models;

/// <summary>Carries what an image is generated from: the provider, the prompt and the references.</summary>
public sealed record ImageGenerationInput(
    string Provider,
    string Prompt,
    string[] ReferenceAssetIds,
    string? ProductId = null,
    string? Model = null);
