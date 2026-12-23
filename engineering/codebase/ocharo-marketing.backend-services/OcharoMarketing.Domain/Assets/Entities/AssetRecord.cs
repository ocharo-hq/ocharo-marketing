namespace OcharoMarketing.Domain.Assets.Entities;

/// <summary>Stores an image and where its bytes are.</summary>
public sealed class AssetRecord
{
    /// <summary>Gets or sets the asset's id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the asset as the desk reads it.</summary>
    public string Json { get; set; } = string.Empty;

    /// <summary>Gets or sets the local blob of an asset stored before WoD Files; else empty.</summary>
    public string BlobPath { get; set; } = string.Empty;

    /// <summary>Gets or sets the WoD Files file with the bytes; null while they are only in the local folder.</summary>
    public string? FileId { get; set; }

    /// <summary>Gets or sets when the asset was stored, as its document says: what the lists order by.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when the asset was archived, as its document says; none for one in use.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
}
