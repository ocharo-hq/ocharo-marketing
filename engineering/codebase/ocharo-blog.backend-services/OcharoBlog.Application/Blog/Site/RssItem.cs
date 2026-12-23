namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents one story of a feed.</summary>
/// <param name="Title">The story's title.</param>
/// <param name="Path">The story's address from the site's root.</param>
/// <param name="Description">The story's excerpt.</param>
/// <param name="Category">The section the story belongs to; none when it has none.</param>
/// <param name="PublishedAt">When the story was first published.</param>
/// <param name="UpdatedAt">When the story last changed.</param>
internal sealed record RssItem(
    string Title,
    string Path,
    string? Description,
    string? Category,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? UpdatedAt);
