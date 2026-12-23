namespace OcharoMarketing.Application.Assets.Models;

/// <summary>Represents an asset as the desk reads it.</summary>
public sealed record AssetModel(
    string Id,
    string FileName,
    string ContentType,
    long ByteLength,
    string Sha256,
    string Provenance,
    string Url,
    string Role,
    DateTimeOffset? CreatedAt = null,
    DateTimeOffset? ArchivedAt = null);
