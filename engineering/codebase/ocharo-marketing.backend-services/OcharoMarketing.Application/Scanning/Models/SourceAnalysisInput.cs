using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Scanning.Models;

/// <summary>Requests one explicit source-image analysis with an idempotent operation identity.</summary>
public sealed record SourceAnalysisInput(
    string OperationId,
    IReadOnlyList<string> AssetIds,
    string Provider = "openai",
    LocaleType Locale = LocaleType.Uz,
    string? Prompt = null);
