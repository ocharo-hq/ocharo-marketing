namespace OcharoMarketing.Domain.Posts.Entities;

/// <summary>Stores one kept revision of a draft.</summary>
public sealed class DraftRevisionRecord
{
    /// <summary>Gets or sets the row's id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the draft's id.</summary>
    public string DraftId { get; set; } = string.Empty;

    /// <summary>Gets or sets the revision's number.</summary>
    public int Revision { get; set; } = 1;

    /// <summary>Gets or sets the draft as it was at this revision.</summary>
    public string Json { get; set; } = string.Empty;
}
