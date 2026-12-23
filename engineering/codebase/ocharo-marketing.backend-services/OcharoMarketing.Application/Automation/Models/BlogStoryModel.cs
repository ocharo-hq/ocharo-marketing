using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>A published Ocharo Blog story from its RSS feed.</summary>
public sealed record BlogStoryModel(
    string Title,
    string Link,
    string Excerpt,
    string? Topic,
    DateTimeOffset? PublishedAt,
    string? DraftId);
