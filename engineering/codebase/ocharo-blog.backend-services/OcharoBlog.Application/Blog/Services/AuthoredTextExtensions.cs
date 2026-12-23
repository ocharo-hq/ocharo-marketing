using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Domain.Blog;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoBlog.Application.Blog.Services;

/// <summary>Extends what an editor saves with the texts in it and the check each must pass.</summary>
internal static class AuthoredTextExtensions
{
    /// <summary>Finds why a save must be refused: one of its texts holds a character XML cannot.</summary>
    /// <param name="texts">Every text of the save.</param>
    /// <returns>The refusal, naming the field and the character; none when each text is sound.</returns>
    public static AppError? FindRefusal(this IEnumerable<AuthoredText> texts)
    {
        foreach (var text in texts)
        {
            if (XmlText.FindForbidden(text.Value) is { } character)
                return BlogErrors.Invalid(
                    $"The {text.Name} holds {character}, a character no page or feed can carry. Delete it, then save "
                    + "again.");
        }

        return null;
    }

    /// <summary>Lists every text of a story.</summary>
    /// <param name="story">The story as the editor sent it.</param>
    public static IEnumerable<AuthoredText> Texts(this ArticleInput story)
    {
        AuthoredText[] own =
        [
            new("address", story.Slug),
            new("topic", story.Topic),
            new("language", story.Language),
            new("publication", story.Publication),
            new("content kind", story.Kind),
            new("title", story.Title),
            new("excerpt", story.Excerpt),
            new("introduction", story.Intro),
            new("format label", story.Format),
            new("reader promise", story.ReaderPromise),
            new("takeaway", story.Takeaway),
            new("closing question", story.ClosingQuestion),
            new("card prompt", story.CardPrompt),
            new("search title", story.SeoTitle),
            new("search description", story.SeoDescription),
            new("translation key", story.TranslationKey),
            new("change summary", story.ChangeSummary),
        ];
        return own
            .Concat(List("list of places", story.Places))
            .Concat(List("list of techniques", story.Techniques))
            .Concat(List("list of motifs", story.Motifs))
            .Concat(List("list of occasions", story.Occasions))
            .Concat(List("list of related stories", story.RelatedSlugs))
            .Concat(List("list of Atlas objects", story.TextileSlugs))
            .Concat(List("list of pieces", story.ProductIds))
            .Concat(story.Sections.SelectMany((section, index) => Texts(section, index + 1)))
            .Concat(story.Sources.SelectMany((source, index) => Texts(source, index + 1)))
            .Concat(story.Cover is { } cover ? Texts(cover) : [])
            .Concat(story.ImageProvenance is { } provenance ? Texts(provenance) : [])
            .Concat(story.Textile is { } textile ? Texts(textile) : []);
    }

    /// <summary>Lists every text of a topic but its key, which holds letters, digits and hyphens only.</summary>
    /// <param name="topic">The topic as the editor sent it.</param>
    public static IEnumerable<AuthoredText> Texts(this TopicDocument topic)
    {
        AuthoredText[] own =
        [
            new("name", topic.Name),
            new("short label", topic.Short),
            new("description", topic.Description),
        ];
        return own.Concat((topic.Translations ?? new Dictionary<string, TopicText>())
            .SelectMany(labels => Texts(labels.Value, labels.Key)));
    }

    /// <summary>Lists every text of the site's settings.</summary>
    /// <param name="site">The settings as the editor sent them.</param>
    public static IEnumerable<AuthoredText> Texts(this SiteSettings site)
    {
        AuthoredText[] own =
        [
            new("site title", site.Title),
            new("line above the title", site.Eyebrow),
            new("masthead description", site.MastheadDescription),
            new("home title", site.HomeTitle),
            new("home description", site.HomeDescription),
            new("footer tagline", site.FooterTagline),
            new("edition note", site.EditionNote),
            new("base URL", site.BaseUrl),
            new("featured story", site.FeaturedSlug),
            new("logo", site.LogoSha256),
            new("hero image", site.HeroSha256),
            new("hero image description", site.HeroAlt),
            new("band image", site.BandSha256),
            new("band image description", site.BandAlt),
        ];
        return own.Concat(site.Links.SelectMany((link, index) => Texts(link, index + 1)));
    }

    private static AuthoredText[] Texts(TopicText labels, string language)
    {
        return
        [
            new($"name in {language}", labels.Name),
            new($"short label in {language}", labels.Short),
            new($"description in {language}", labels.Description),
        ];
    }

    private static AuthoredText[] Texts(SiteLink link, int number)
    {
        return [new($"label of link {number}", link.Label), new($"address of link {number}", link.Url)];
    }

    private static IEnumerable<AuthoredText> Texts(ArticleSection section, int number)
    {
        return new[] { new AuthoredText($"heading of section {number}", section.Heading) }
            .Concat(List($"format of section {number}", [section.Format]))
            .Concat(List($"text of section {number}", section.Paragraphs))
            .Concat(List($"list of section {number}", section.List));
    }

    private static AuthoredText[] Texts(ArticleSource source, int number)
    {
        return
        [
            new($"label of source {number}", source.Label),
            new($"address of source {number}", source.Url),
            new($"claim of source {number}", source.Supports),
        ];
    }

    private static AuthoredText[] Texts(ArticleCover cover)
    {
        return
        [
            new("cover image", cover.MediaSha256),
            new("cover description", cover.Alt),
            new("cover caption", cover.Caption),
            new("card class of the cover", cover.CardClass),
        ];
    }

    private static AuthoredText[] Texts(ImageProvenance provenance)
    {
        return
        [
            new("image provenance", provenance.Kind),
            new("image credit", provenance.Credit),
            new("image rights statement", provenance.Rights),
            new("address of the image source", provenance.SourceUrl),
        ];
    }

    private static AuthoredText[] Texts(TextileDetails textile)
    {
        return
        [
            new("object id", textile.ObjectId),
            new("collection", textile.Collection),
            new("place", textile.Place),
            new("period", textile.Period),
            new("materials field", textile.Materials),
            new("technique", textile.Technique),
            new("dimensions field", textile.Dimensions),
            new("maker", textile.Maker),
            new("attribution note", textile.AttributionNote),
        ];
    }

    private static IEnumerable<AuthoredText> List(string name, IEnumerable<string?>? values)
    {
        return (values ?? []).Select(value => new AuthoredText(name, value));
    }
}
