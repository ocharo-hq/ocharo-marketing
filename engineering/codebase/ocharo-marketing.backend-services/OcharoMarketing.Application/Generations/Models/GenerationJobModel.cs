using OcharoMarketing.Domain.Generations.Enums;

namespace OcharoMarketing.Application.Generations.Models;

/// <summary>Represents a generation job as the desk reads it.</summary>
public sealed record GenerationJobModel(
    string Id,
    GenerationJobType Kind,
    string Provider,
    string Prompt,
    string? ProductId,
    GenerationJobStatus Status,
    DateTimeOffset CreatedAt,
    string[] OutputAssetIds,
    string? Message)
{
    /// <summary>Gets the images the job was asked to work from; empty for a card or a job without any.</summary>
    public string[] ReferenceAssetIds { get; init; } = [];

    /// <summary>Gets the model asked for; null when the provider's default was left to choose.</summary>
    public string? Model { get; init; }
}
