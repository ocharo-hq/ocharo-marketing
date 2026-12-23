using OcharoMarketing.Application.Cards.Models;

namespace OcharoMarketing.Infrastructure.Cards.Services;

/// <summary>Represents what a queued card job draws.</summary>
/// <param name="Html">The finished document of a job an earlier release queued; none since.</param>
/// <param name="PresetId">The card's preset.</param>
/// <param name="Recipe">What the document is built from at render time.</param>
public sealed record CardRenderPayload(string? Html, string PresetId, CardRenderRecipeModel? Recipe = null);
