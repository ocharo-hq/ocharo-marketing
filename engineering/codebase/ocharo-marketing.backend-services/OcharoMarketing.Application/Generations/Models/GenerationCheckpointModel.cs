using OcharoMarketing.Application.Generations.Enums;
using OcharoMarketing.Application.Providers;

namespace OcharoMarketing.Application.Generations.Models;

/// <summary>Represents the last durable step of a paid job.</summary>
/// <param name="Progress">The step; none on a checkpoint an earlier release wrote.</param>
/// <param name="Receipt">The provider's id for the work; none until it answers.</param>
/// <param name="Model">The provider's model; none until it answers.</param>
/// <param name="Images">The kept images; none before <see cref="GenerationProgressStatus.Generated"/>.</param>
public sealed record GenerationCheckpointModel(
    GenerationProgressStatus? Progress,
    ProviderReceipt? Receipt = null,
    string? Model = null,
    IReadOnlyList<KeptImageModel>? Images = null);
