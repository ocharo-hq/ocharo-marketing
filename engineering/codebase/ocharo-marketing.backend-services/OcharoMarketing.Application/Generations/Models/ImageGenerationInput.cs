namespace OcharoMarketing.Application.Generations.Models;

/// <summary>Represents ImageGeneration data for the local marketing workflow.</summary>
public sealed record ImageGenerationInput(
    string Provider,
    string Prompt,
    string[] ReferenceAssetIds,
    string? ProductId = null,
    string? Model = null);
