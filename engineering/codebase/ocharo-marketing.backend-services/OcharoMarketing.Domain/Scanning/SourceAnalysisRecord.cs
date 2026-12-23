using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Scanning.Enums;

namespace OcharoMarketing.Domain.Scanning;

/// <summary>Preserves source evidence and separately reviewed assistance text.</summary>
public sealed class SourceAnalysisRecord
{
    public string Id { get; set; } = string.Empty;
    public int Revision { get; set; } = 1;
    public SourceAnalysisStatus Status { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string? Model { get; set; }
    public LocaleType Locale { get; set; }
    public string Prompt { get; set; } = string.Empty;
    public string SourcesJson { get; set; } = "[]";
    public string RequestFingerprint { get; set; } = string.Empty;
    public string? SuggestedText { get; set; }
    public string? ReviewedText { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}
