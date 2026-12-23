using OcharoBlog.Application.Blog.Enums;
using OcharoBlog.Application.Blog.Models;

namespace OcharoBlog.Application.Blog.Site;

public sealed partial class PublicationSiteService
{
    /// <summary>Represents where a catalogue page is in another language.</summary>
    /// <param name="Path">The address, without its language.</param>
    /// <param name="IsSamePage">Whether it is the page itself, or only the collection or edition it belongs to.</param>
    private readonly record struct CataloguePageLink(string Path, bool IsSamePage);

    /// <summary>Holds how long a page waits to learn which other languages have it.</summary>
    private static readonly TimeSpan CounterpartDeadline = TimeSpan.FromSeconds(2);

    /// <summary>Tells whether the release has the page a path names; one that could not be read may have it.</summary>
    private static bool HasCataloguePage(CatalogueSnapshot release, string locale, string[] segments)
    {
        return release.Status == CatalogueReleaseStatus.Unavailable
            || Counterpart(release, locale, release, locale, segments) is not null;
    }

    /// <summary>Finds a catalogue page in each language that has it, or else what it belongs to.</summary>
    /// <remarks>A language that answers late is left out; its read goes on, so the next page finds it.</remarks>
    /// <param name="release">The release the page is rendered from.</param>
    /// <param name="locale">The page's language.</param>
    /// <param name="segments">The page's path.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The links by language.</returns>
    private async Task<IReadOnlyDictionary<string, CataloguePageLink>> FindCounterpartsAsync(
        CatalogueSnapshot release,
        string locale,
        string[] segments,
        CancellationToken ct)
    {
        var locales = (release.AvailableLocales ?? [])
            .Where(CatalogueLanguages.Supported)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        CataloguePageLink? Link(CatalogueSnapshot there, string language) =>
            Counterpart(release, locale, there, language, segments) is { } page
                ? new CataloguePageLink(page, IsSamePage: true)
                : segments.Length > 3 && Counterpart(release, locale, there, language, segments[..3]) is { } parent
                    ? new CataloguePageLink(parent, IsSamePage: false)
                    : null;

        var links = await Task.WhenAll(locales.Select(async language =>
        {
            // The release proves its home exists in each of its languages.
            if (segments.Length == 1) return new CataloguePageLink("/catalogue/", IsSamePage: true);
            if (language == locale) return Link(release, locale);
            try
            {
                var there = await catalogue.GetRecentCatalogueAsync(language, CancellationToken.None)
                    .WaitAsync(CounterpartDeadline, time, ct);
                return Link(there, language);
            }
            catch (TimeoutException)
            {
                return null;
            }
        }));

        return locales.Zip(links)
            .Where(page => page.Second is not null)
            .ToDictionary(page => page.First, page => page.Second!.Value, StringComparer.Ordinal);
    }

    /// <summary>Finds in one language's release the page a path names in another's; none when it lacks it.</summary>
    private static string? Counterpart(
        CatalogueSnapshot here,
        string locale,
        CatalogueSnapshot there,
        string language,
        string[] segments)
    {
        CatalogueCollection? Same(CatalogueCollection? collection) => collection is null
            ? null
            : VisibleCatalogues(there, language).FirstOrDefault(other => other.Id == collection.Id);

        switch (segments)
        {
            case ["catalogue", "pieces", var slug]:
                return FindPiece(here.Products, slug) is { } piece
                    && there.Products.FirstOrDefault(other => other.Id == piece.Id) is { } samePiece
                        ? ProductPath(samePiece)
                        : null;

            case ["catalogue", "collections", var slug, .. var rest]:
                var shown = VisibleCatalogues(here, locale).FirstOrDefault(item => item.Slug == slug);
                if (Same(shown) is not { } collection) return null;
                if (rest is not ["pages", var section]) return CollectionPath(collection);
                return collection.Web?.Pages.FirstOrDefault(page => page.Id == section) is { } sameSection
                    ? CollectionPagePath(collection, sameSection)
                    : null;

            case ["catalogue", "editions", var id, .. var rest]:
                var edition = here.Edition?.Id == id
                    ? there.Edition is { } main && (language == locale || main.Locale == language) ? main : null
                    : Same(VisibleCatalogues(here, locale).FirstOrDefault(item => item.Pdf?.Id == id))?.Pdf;
                if (edition is null) return null;
                if (rest is not ["pages", var pageId]) return EditionPath(edition);
                return edition.Pages.FirstOrDefault(page => page.Id == pageId) is { } samePage
                    ? EditionPagePath(edition, samePage)
                    : null;

            default:
                return null;
        }
    }
}
