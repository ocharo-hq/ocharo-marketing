namespace OcharoMarketing.Domain.Assets.Entities;

/// <summary>Stores the WoD Files file with an approved draft revision's export ZIP.</summary>
public sealed class ExportFileRecord
{
    /// <summary>Gets or sets the exported draft.</summary>
    public string DraftId { get; set; } = string.Empty;

    /// <summary>Gets or sets the approved revision the export froze.</summary>
    public int Revision { get; set; }

    /// <summary>Gets or sets the SHA-256 of the ZIP's bytes, which a read checks.</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>Gets or sets the WoD Files file.</summary>
    public string FileId { get; set; } = string.Empty;
}
