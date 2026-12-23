namespace OcharoMarketing.Domain.Posts.Entities;

/// <summary>Stores a draft at its latest revision.</summary>
public sealed class DraftRecord
{
    /// <summary>Gets or sets the draft's id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the latest revision, which a write must name.</summary>
    public int Revision { get; set; } = 1;

    /// <summary>Gets or sets the revision approved last; null while none is.</summary>
    public int? ApprovedRevision { get; set; } = null;

    /// <summary>Gets or sets the draft as the desk reads it.</summary>
    public string Json { get; set; } = string.Empty;

    /// <summary>Gets or sets when the draft was last saved, as its document says: what the lists order by.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Gets or sets when the draft was archived, as its document says; none for one in use.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
}
