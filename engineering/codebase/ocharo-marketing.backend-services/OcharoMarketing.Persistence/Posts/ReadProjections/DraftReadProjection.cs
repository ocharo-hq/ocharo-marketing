namespace OcharoMarketing.Persistence.Posts.ReadProjections;

/// <summary>Represents a draft's document with the fields a list filters and orders by.</summary>
internal sealed record DraftReadProjection
{
    /// <summary>Gets the draft's id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the draft's document.</summary>
    public required string Json { get; init; }

    /// <summary>Gets the title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the review status.</summary>
    public required string Status { get; init; }

    /// <summary>Gets when the draft was last saved.</summary>
    public required DateTimeOffset UpdatedAt { get; init; }

    /// <summary>Gets when the draft was archived; none for one in use.</summary>
    public required DateTimeOffset? ArchivedAt { get; init; }
}
