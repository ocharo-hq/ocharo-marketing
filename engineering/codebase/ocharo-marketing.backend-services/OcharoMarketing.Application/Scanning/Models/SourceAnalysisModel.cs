using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Scanning.Enums;

namespace OcharoMarketing.Application.Scanning.Models;

/// <summary>Separates generated observations from operator-reviewed copy.</summary>
public sealed record SourceAnalysisModel(
    string Id,
    int Revision,
    SourceAnalysisStatus Status,
    string Provider,
    string? Model,
    LocaleType Locale,
    string Prompt,
    IReadOnlyList<SourceEvidence> Sources,
    string? SuggestedText,
    string? ReviewedText,
    string Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ReviewedAt);
