using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Tests.Integration;

/// <summary>Builds the stories the storage and lifecycle tests save.</summary>
internal static class StoryInputs
{
    /// <summary>Returns a Blog story in the seeded topic <c>style</c> that may be published as it is.</summary>
    /// <param name="slug">The story's address.</param>
    public static ArticleInput Story(string slug)
    {
        return new ArticleInput
        {
            Slug = slug,
            Topic = "style",
            Title = "A story",
            Language = "en",
            Publication = "blog",
            Kind = "story",
            Places = [],
            Techniques = [],
            Motifs = [],
            Occasions = [],
            TextileSlugs = [],
            RelatedSlugs = [],
            ProductIds = [],
            Excerpt = "An excerpt.",
            Intro = "An introduction.",
            Sections = [new ArticleSection("First", ["One paragraph."], null, [0])],
            Sources = [new ArticleSource("A museum record", "https://example.org/record", null)],
        };
    }

    /// <summary>Returns an Atlas object record, which stories may link as a textile.</summary>
    /// <param name="slug">The record's address.</param>
    public static ArticleInput Textile(string slug)
    {
        return Story(slug) with { Publication = "atlas", Kind = "textile" };
    }
}
