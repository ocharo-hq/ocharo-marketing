namespace OcharoMarketing.Application.Posts.Models;

/// <summary>Holds what the scan of a pasted text found: a summary, suggestions and issues.</summary>
public sealed record ScanModel(string Summary, string[] Suggestions, string[] Issues);
