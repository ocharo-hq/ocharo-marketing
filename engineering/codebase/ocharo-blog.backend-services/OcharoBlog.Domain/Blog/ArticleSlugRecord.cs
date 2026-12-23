namespace OcharoBlog.Domain.Blog;

/// <summary>An address a story held before it was renamed; no current story holds it.</summary>
public sealed class ArticleSlugRecord
{
    /// <summary>Gets or sets the former address.</summary>
    public string Slug { get; set; } = "";

    /// <summary>Gets or sets the id of the story that held the address.</summary>
    public Guid ArticleId { get; set; }

    /// <summary>Gets or sets when the story took another address.</summary>
    public DateTimeOffset ReplacedAt { get; set; }
}
