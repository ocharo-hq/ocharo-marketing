namespace OcharoMarketing.Application.Core.Models;

/// <summary>Holds the brand a post speaks for: its name, time zone and handle.</summary>
public sealed record BrandModel(string Name, string Timezone, string? Handle);
