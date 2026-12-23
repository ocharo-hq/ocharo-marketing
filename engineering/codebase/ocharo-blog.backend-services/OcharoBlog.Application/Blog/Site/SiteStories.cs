using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents the stories a render reads.</summary>
/// <param name="Documents">The stories, newest first.</param>
/// <param name="UpdatedAt">When each story was last saved, by its address.</param>
internal sealed record SiteStories(
    IReadOnlyList<ArticleDocument> Documents,
    IReadOnlyDictionary<string, DateTimeOffset> UpdatedAt)
{
    /// <summary>Gets the reading of a page that shows no story.</summary>
    public static SiteStories None { get; } = new([], new Dictionary<string, DateTimeOffset>());

    /// <summary>Reads the documents of stored stories, in the order given.</summary>
    /// <param name="records">The stored stories.</param>
    public static SiteStories From(IReadOnlyList<ArticleRecord> records)
    {
        return new SiteStories(
            records.Select(record => BlogJson.Read<ArticleDocument>(record.Json)).ToList(),
            records.ToDictionary(record => record.Slug, record => record.UpdatedAt, StringComparer.Ordinal));
    }

    /// <summary>Lists the images the stories' covers use.</summary>
    public IEnumerable<string> Covers()
    {
        return Documents.Select(story => story.Cover?.MediaSha256).OfType<string>();
    }
}
