namespace OcharoMarketing.Application.Generations.Models;

/// <summary>Represents a paid image kept on this host until it is stored as an asset.</summary>
/// <param name="Path">The local blob holding its bytes.</param>
/// <param name="ContentType">The image's media type.</param>
public sealed record KeptImageModel(string Path, string ContentType);
