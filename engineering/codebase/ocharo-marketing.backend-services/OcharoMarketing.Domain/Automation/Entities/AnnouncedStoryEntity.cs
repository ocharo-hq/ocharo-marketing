namespace OcharoMarketing.Domain.Automation.Entities;

/// <summary>Represents a Blog story a draft already announces.</summary>
public sealed class AnnouncedStoryEntity
{
    /// <summary>Gets or sets the story's address.</summary>
    public string Link { get; set; } = string.Empty;

    /// <summary>Gets or sets the draft announcing it.</summary>
    public string DraftId { get; set; } = string.Empty;
}
