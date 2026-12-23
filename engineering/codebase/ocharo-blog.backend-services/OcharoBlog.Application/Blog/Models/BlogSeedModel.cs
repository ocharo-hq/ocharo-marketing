using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Application.Blog.Models;

/// <summary>Represents the first content of an empty blog, stored whole or not at all.</summary>
/// <param name="Topics">The topics.</param>
/// <param name="Articles">The stories, each at its first revision.</param>
/// <param name="Summary">The first line of every story's history.</param>
/// <param name="Settings">The site settings.</param>
/// <param name="ExpectedSettingsRevision">The settings revision the seed was built on; 0 when none is stored.</param>
public sealed record BlogSeedModel(
    IReadOnlyList<TopicRecord> Topics,
    IReadOnlyList<ArticleRecord> Articles,
    string Summary,
    SiteSettingsRecord Settings,
    int ExpectedSettingsRevision);
