using System.Globalization;
using System.Net;
using OcharoBlog.Application.Blog.Enums;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Application.Blog.Settings;
using OcharoBlog.Domain.Blog;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Publication-specific public experiences over the same reviewed editorial documents.</summary>
public sealed partial class PublicationSiteService(
    IBlogRepository repository, SiteService blog, ICatalogueFeed catalogue, TimeProvider time,
    PublicationSiteOptions? options = null)
{
    private sealed record Model(SiteSettings Settings, IReadOnlyList<ArticleDocument> Documents,
        IReadOnlyList<CatalogueProduct> Products,
        SiteImages Images, bool Preview, CatalogueEdition? Edition, string Locale, bool IsStaticExport =
            false, string? CatalogueAdminUrl =
                null, IReadOnlyList<string>? AvailableLocales =
                    null, IReadOnlyList<CatalogueCollection>? Catalogues =
                        null, CatalogueReleaseStatus CatalogueStatus = CatalogueReleaseStatus.Available,
        IReadOnlyDictionary<string, DateTimeOffset>? UpdatedAt = null,
        IReadOnlyDictionary<string, CataloguePageLink>? Counterparts = null);

    /// <summary>Holds the widest a card shows its image, in CSS pixels.</summary>
    private const int CardImageWidth = 480;

    /// <summary>Holds the widest a page shows its leading image, in CSS pixels.</summary>
    private const int LeadImageWidth = 760;

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");
    public static string Token(string text) =>
        string.Concat(text.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
    private static string Join(IEnumerable<string> parts) => string.Concat(parts);
    private static string Title(string app) => app switch
    {
        "atlas" => "Ocharo Atlas",
        "wear" => "Ocharo Wear",
        _ => "Ocharo Catalogue"
    };
    private static bool Object(ArticleDocument d) => d.Kind is "textile" or "archive";
    private static string ProductPath(CatalogueProduct p) =>
        "/catalogue/pieces/" + Uri.EscapeDataString(p.Slug ?? p.Id) + "/";

    /// <summary>Reads the English stories a path shows, drafts too in a preview.</summary>
    private async Task<SiteStories> GetStoriesAsync(string[] segments, bool preview, CancellationToken ct)
    {
        if (preview)
        {
            var all = SiteStories.From((await repository.GetArticlesAsync(ct))
                .Where(r => r.Status is ArticleStatus.Published or ArticleStatus.Draft or ArticleStatus.Scheduled)
                .ToList());
            return all with { Documents = Ordered(all.Documents.Where(d => d.Language == "en")) };
        }

        // Of the catalogue's pages only a piece shows stories, those of any publication that name it.
        if (segments is ["catalogue", ..] and not ["catalogue", "pieces", _]) return SiteStories.None;

        // A document or a piece links stories of every publication; the other pages show their own app's only.
        var publication = segments is ["atlas" or "wear", ..] && DocumentSlug(segments) is null ? segments[0] : null;
        var published = SiteStories.From(await repository.GetPublishedArticlesAsync(publication, "en", ct));
        return published with { Documents = Ordered(published.Documents) };
    }

    private static List<ArticleDocument> Ordered(IEnumerable<ArticleDocument> documents)
    {
        return documents.OrderByDescending(d => d.PublishedAt).ThenBy(d => d.Title, StringComparer.Ordinal).ToList();
    }

    /// <summary>Builds everything a render needs.</summary>
    /// <param name="stories">The stories the page shows.</param>
    /// <param name="releaseRead">The catalogue read under way, which Brand's read joins.</param>
    /// <param name="locale">The content language of the catalogue.</param>
    /// <param name="mediaUrl">Names a stored image's copy at a width.</param>
    /// <param name="preview">Whether an editor's preview renders.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The model the pages read.</returns>
    private async Task<Model> BuildModelAsync(
        SiteStories stories,
        Task<CatalogueSnapshot> releaseRead,
        string locale,
        Func<string, int, string> mediaUrl,
        bool preview,
        CancellationToken ct)
    {
        var settingsRead = blog.GetSettingsAsync(ct);
        await Task.WhenAll(settingsRead, releaseRead);
        var release = await releaseRead;
        var settings = await settingsRead;

        return new Model(
            settings,
            stories.Documents,
            release.Products,
            await blog.GetImagesAsync(settings, stories.Covers(), mediaUrl, ct),
            preview,
            release.Edition,
            locale,
            CatalogueAdminUrl: SafeAdminUrl(options?.CatalogueAdminUrl),
            AvailableLocales: release.AvailableLocales,
            Catalogues: VisibleCatalogues(release, locale),
            CatalogueStatus: release.Status,
            UpdatedAt: stories.UpdatedAt);
    }

    /// <summary>Builds what a page without stories or pieces needs: its settings and Brand's logo.</summary>
    private Task<Model> BuildBareModelAsync(string locale, CancellationToken ct)
    {
        return BuildModelAsync(
            SiteStories.None,
            Task.FromResult(new CatalogueSnapshot([])),
            locale,
            SiteService.LiveMedia,
            false,
            ct);
    }

    /// <summary>Reads the release for the pieces beside a document; none is read when it names no piece.</summary>
    private Task<CatalogueSnapshot> ReadPiecesAsync(ArticleDocument? document, string locale, CancellationToken ct)
    {
        return document is { ProductIds.Count: > 0 }
            ? catalogue.GetRecentCatalogueAsync(locale, ct)
            : Task.FromResult(new CatalogueSnapshot([]));
    }

    private static string? SafeAdminUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl)) return null;
        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && uri.IsWellFormedOriginalString()
            && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0
            && uri.Query.Length == 0 && uri.Fragment.Length == 0 ? uri.AbsoluteUri : null;
    }

    private static string PreviewLinks(string html) => new[] { "atlas", "wear", "catalogue" }.Aggregate(html,
        (page, app) => page
            .Replace($"href=\"/{app}/", $"href=\"/preview/apps/{app}/", StringComparison.Ordinal)
            .Replace($"action=\"/{app}/", $"action=\"/preview/apps/{app}/", StringComparison.Ordinal));

    public async Task<SitePage?> RenderAsync(
        string path,
        IReadOnlyDictionary<string, string>? query,
        CancellationToken ct,
        bool preview = false)
    {
        if (path.EndsWith("/boot-splash.css", StringComparison.Ordinal)) return SiteTheme.BootSplash.ToPage();
        if (path.EndsWith("/site.css", StringComparison.Ordinal)) return SiteTheme.Apps.ToPage();
        if (path.EndsWith("/site.js", StringComparison.Ordinal)) return SiteTheme.AppsScript.ToPage();
        var arguments = query ?? new Dictionary<string, string>();
        var locale = CatalogueLanguages.Normalize(arguments.GetValueOrDefault("locale"));
        var segments = Segments(path);
        if (!IsRoute(segments)) return null;

        // A miss is told before the model is built: the not-found page that answers it builds its own.
        var stories = await GetStoriesAsync(segments, preview, ct);
        var document = DocumentAt(stories.Documents, segments);
        if (document is null && DocumentSlug(segments) is { } slug)
            return preview ? null : await blog.FindMovedAsync(slug, ct);
        if (IsTagRoute(segments) && TagName(stories.Documents, segments[0], segments[1], segments[2]) is null)
            return null;

        // A catalogue route shows a withdrawal at once; the other apps only show pieces beside a document.
        var isCatalogue = IsCatalogueRoute(segments);
        var releaseRead = isCatalogue
            ? catalogue.GetCatalogueAsync(ct, locale)
            : ReadPiecesAsync(document, locale, ct);
        if (isCatalogue && segments.Length > 1 && !HasCataloguePage(await releaseRead, locale, segments)) return null;
        var model = await BuildModelAsync(stories, releaseRead, locale, SiteService.LiveMedia, preview, ct);

        if (isCatalogue && model.CatalogueStatus == CatalogueReleaseStatus.Unavailable)
            return Html(CatalogueUnavailable(model), preview) with { Status = SitePageStatus.Unavailable };
        if (isCatalogue && !preview)
            model = model with { Counterparts = await FindCounterpartsAsync(await releaseRead, locale, segments, ct) };
        if (segments is ["atlas" or "wear", "feed.xml"])
            return new SitePage(Feed(model, segments[0]), "application/rss+xml; charset=utf-8");
        return Render(model, path, arguments) is { } page ? Html(page, preview) : null;
    }

    /// <summary>Renders the page an app answers an address of its own that no page has.</summary>
    /// <param name="path">The address, under the app's root.</param>
    /// <param name="query">The address's query, which names a catalogue's language.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task<SitePage> RenderNotFoundAsync(
        string path,
        IReadOnlyDictionary<string, string> query,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var app = Segments(path)[0].ToLowerInvariant();
        var model = await BuildBareModelAsync(CatalogueLanguages.Normalize(query.GetValueOrDefault("locale")), ct);
        return Html(NotFound(model, app), false) with { Status = SitePageStatus.NotFound };
    }

    private static SitePage Html(string page, bool preview)
    {
        return new SitePage(preview ? PreviewLinks(page) : page, "text/html; charset=utf-8");
    }

    public async Task<Result<string>> PreviewAsync(Guid id, CancellationToken ct)
    {
        if (await repository.FindArticleAsync(id, ct) is not { } record)
            return Result<string>.Fail(BlogErrors.NotFound("Editorial item"));
        var d = BlogJson.Read<ArticleDocument>(record.Json);
        var stories = await GetStoriesAsync([d.Publication], true, ct);
        if (!stories.Documents.Any(x => x.Slug == d.Slug))
            stories = stories with { Documents = [.. stories.Documents, d] };
        var pieces = ReadPiecesAsync(d, "en", ct);
        var model = await BuildModelAsync(stories, pieces, "en", SiteService.LiveMedia, true, ct);
        return Result<string>.Ok(PreviewLinks(Detail(model, d)));
    }

    private static string[] Segments(string path)
    {
        return path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Tells whether a path has the shape of a page of Atlas, Wear or the Catalogue.</summary>
    private static bool IsRoute(string[] segments)
    {
        return segments is ["atlas"] or ["atlas", "gallery" or "stories" or "about" or "feed.xml"]
                or ["wear"] or ["wear", "guides" or "feed.xml"]
            || DocumentSlug(segments) is not null || IsTagRoute(segments) || IsCatalogueRoute(segments);
    }

    /// <summary>Tells whether a path names a tag of Atlas or Wear.</summary>
    private static bool IsTagRoute(string[] segments)
    {
        return segments is ["atlas" or "wear", _, _] && TagAxes(segments[0]).Contains(segments[1]);
    }

    /// <summary>Tells whether a path is one the released catalogue answers.</summary>
    private static bool IsCatalogueRoute(string[] segments)
    {
        return segments is ["catalogue"]
            or ["catalogue", "pieces", _]
            or ["catalogue", "collections" or "editions", _]
            or ["catalogue", "collections" or "editions", _, "pages", _];
    }

    /// <summary>Reads the address segment of the document a path names; none for any other path.</summary>
    private static string? DocumentSlug(string[] segments)
    {
        return segments is ["atlas", "textiles" or "stories", _] or ["wear", "guides", _] ? segments[2] : null;
    }

    /// <summary>Finds the Atlas or Wear document a path names; none for any other path.</summary>
    private static ArticleDocument? DocumentAt(IReadOnlyList<ArticleDocument> documents, string[] segments)
    {
        return segments switch
        {
            ["atlas", "textiles", var slug] =>
                documents.FirstOrDefault(d => d.Publication == "atlas" && Object(d) && d.Slug == slug),
            ["atlas", "stories", var slug] =>
                documents.FirstOrDefault(d => d.Publication == "atlas" && !Object(d) && d.Slug == slug),
            ["wear", "guides", var slug] =>
                documents.FirstOrDefault(d => d.Publication == "wear" && d.Slug == slug),
            _ => null,
        };
    }

    private static string? Render(Model m, string path, IReadOnlyDictionary<string, string> q)
    {
        var p = Segments(path);
        var result = p switch
        {
            ["atlas"] => AtlasHome(m),
            ["atlas", "gallery"] => Gallery(m, q),
            ["atlas", "stories"] => StoryIndex(m, "atlas"),
            ["atlas", "about"] => About(m),
            ["atlas", "textiles" or "stories", _] or ["wear", "guides", _] =>
                DocumentAt(m.Documents, p) is { } d ? Detail(m, d) : null,
            ["atlas", var axis, var value] when TagName(m.Documents, "atlas", axis, value) is { } tag =>
                Gallery(m, With(q, axis, value), new TagPage(axis, value, tag)),
            ["wear"] => WearHome(m, q),
            ["wear", "guides"] => StoryIndex(m, "wear"),
            ["wear", var axis, var value] when TagName(m.Documents, "wear", axis, value) is { } tag =>
                WearHome(m, With(q, axis, value), new TagPage(axis, value, tag)),
            ["catalogue"] => m.Catalogues is { Count: > 0 } ? CatalogueGallery(m, q) : Catalogue(m, q),
            ["catalogue", "collections", var slug] =>
                m.Catalogues?.FirstOrDefault(c => c.Slug == slug) is { } collection
                    ? WebCatalogue(m, collection)
                    : null,
            ["catalogue", "collections", var slug, "pages", var pageId] =>
                m.Catalogues?.FirstOrDefault(c => c.Slug == slug) is { Web: not null } collection
                    && collection.Web.Pages.FirstOrDefault(page => page.Id == pageId) is { } webPage
                        ? WebCatalogue(m, collection, webPage)
                        : null,
            ["catalogue", "editions", var editionId] =>
                FindEdition(m, editionId) is { } edition ? Edition(m, edition) : null,
            ["catalogue", "editions", var editionId, "pages", var pageId] => FindEdition(m, editionId) is { } edition
                && edition.Pages.FirstOrDefault(p => p.Id == pageId) is { } page ? EditionPage(m, edition, page) : null,
            ["catalogue", "pieces", var slug] =>
                FindPiece(m.Products, slug) is { } product
                    ? Product(m, product)
                    : null,
            _ => null,
        };
        return result is not null && p.FirstOrDefault() == "catalogue"
            ? LocalizeCatalogueLinks(result, m.Locale)
            : result;
    }

    /// <summary>Names the tag axes an app has pages for.</summary>
    private static IReadOnlyList<string> TagAxes(string app)
    {
        return app switch
        {
            "atlas" => ["places", "techniques", "motifs"],
            "wear" => ["occasions"],
            _ => [],
        };
    }

    private static IReadOnlyList<string> Tags(ArticleDocument d, string axis)
    {
        return axis switch
        {
            "places" => d.Places,
            "techniques" => d.Techniques,
            "motifs" => d.Motifs,
            "occasions" => d.Occasions,
            _ => [],
        };
    }

    /// <summary>Lists the documents an app's tag pages filter: Atlas objects, or every Wear guide.</summary>
    private static IEnumerable<ArticleDocument> TagDocuments(IReadOnlyList<ArticleDocument> documents, string app)
    {
        return documents.Where(d => d.Publication == app && (app != "atlas" || Object(d)));
    }

    /// <summary>Represents the tag a page lists the documents of.</summary>
    /// <param name="Axis">The tag's axis, such as <c>places</c>.</param>
    /// <param name="Token">The tag as addresses carry it.</param>
    /// <param name="Name">The tag as its documents write it.</param>
    private sealed record TagPage(string Axis, string Token, string Name);

    /// <summary>Finds the tag an app's page lists documents of; none when no document carries it.</summary>
    private static string? TagName(
        IReadOnlyList<ArticleDocument> documents,
        string app,
        string axis,
        string token)
    {
        return token.Length > 0 && TagAxes(app).Contains(axis)
            ? TagDocuments(documents, app).SelectMany(d => Tags(d, axis)).FirstOrDefault(tag => Token(tag) == token)
            : null;
    }

    /// <summary>Lists every tag page an app has, with when a document it lists was last saved.</summary>
    private static IEnumerable<SitemapEntry> TagEntries(Model m, string app)
    {
        return TagAxes(app)
            .SelectMany(axis => TagDocuments(m.Documents, app)
                .SelectMany(d => Tags(d, axis).Select(tag => (Token: Token(tag), UpdatedAt: UpdatedAt(m, d))))
                .Where(tag => tag.Token.Length > 0)
                .GroupBy(tag => tag.Token)
                .Select(tag => new SitemapEntry($"/{app}/{axis}/{tag.Key}/", tag.Max(d => d.UpdatedAt))));
    }

    /// <summary>Puts a tag page's own axis over the filter its address carries.</summary>
    private static Dictionary<string, string> With(IReadOnlyDictionary<string, string> q, string axis, string token)
    {
        return new Dictionary<string, string>(q) { [axis] = token };
    }

    private static DateTimeOffset? UpdatedAt(Model m, ArticleDocument d)
    {
        return m.UpdatedAt is { } all && all.TryGetValue(d.Slug, out var at) ? at : null;
    }

    /// <summary>Lists the pages of an app, each once by its address.</summary>
    private static List<SitemapEntry> Pages(Model m, string app)
    {
        var documents = m.Documents.Where(d => d.Publication == app).ToList();
        var latest = documents.Max(d => UpdatedAt(m, d));
        var pages = new List<SitemapEntry> { new($"/{app}/", latest) };
        if (app == "atlas")
            pages.AddRange([new("/atlas/gallery/", latest), new("/atlas/stories/", latest), new("/atlas/about/")]);
        if (app == "wear") pages.Add(new("/wear/guides/", latest));
        pages.AddRange(documents.Select(d => new SitemapEntry(Publications.Path(d), UpdatedAt(m, d))));
        pages.AddRange(TagEntries(m, app));
        if (app == "catalogue") pages.AddRange(CataloguePages(m));
        return pages.DistinctBy(page => page.Path).ToList();
    }

    private static IEnumerable<SitemapEntry> CataloguePages(Model m)
    {
        return m.Products.Select(p => new SitemapEntry(ProductPath(p)))
            .Concat(Editions(m).SelectMany(edition => edition.Pages
                .Select(page => EditionPagePath(edition, page))
                .Prepend(EditionPath(edition))
                .Select(path => new SitemapEntry(path, edition.ReleasedAt))))
            .Concat((m.Catalogues ?? []).SelectMany(collection => (collection.Web?.Pages ?? [])
                .Select(page => CollectionPagePath(collection, page))
                .Prepend(CollectionPath(collection))
                .Select(path => new SitemapEntry(path, collection.UpdatedAt))));
    }

    /// <summary>Lists the pages of Atlas, Wear and the Catalogue a sitemap names.</summary>
    /// <param name="ct">The cancellation token.</param>
    internal async Task<IReadOnlyList<SitemapEntry>> GetSitemapAsync(CancellationToken ct)
    {
        var stories = SiteStories.From(await repository.GetPublishedArticlesAsync(null, "en", ct));
        var release = catalogue.GetRecentCatalogueAsync("en", ct);
        var model = await BuildModelAsync(stories, release, "en", SiteService.LiveMedia, false, ct);
        return new[] { "atlas", "wear", "catalogue" }.SelectMany(app => SitemapOf(model, app)).ToList();
    }

    /// <summary>Lists an app's pages at the addresses their canonical links name.</summary>
    private static IEnumerable<SitemapEntry> SitemapOf(Model m, string app)
    {
        if (app != "catalogue") return Pages(m, app);

        // The release proves its home exists in each language; the other pages are linked from there.
        var homes = (m.IsStaticExport ? [] : m.AvailableLocales ?? [])
            .Where(CatalogueLanguages.Supported)
            .Select(locale => new SitemapEntry(CatalogueLocaleUrl("/catalogue/", locale)));
        return Pages(m, app).Select(page => page with { Path = CatalogueLocaleUrl(page.Path, m.Locale) }).Concat(homes);
    }

    /// <summary>Renders the news feed of Atlas or Wear.</summary>
    private static string Feed(Model m, string app)
    {
        var items = m.Documents.Where(d => d.Publication == app)
            .Select(d => new RssItem(
                d.Title,
                Publications.Path(d),
                d.Excerpt,
                d.Format,
                d.PublishedAt,
                UpdatedAt(m, d)));
        return new RssChannel(
                Title(app),
                app == "atlas" ? AtlasDescription : WearDescription,
                "en",
                m.Settings.BaseUrl,
                $"/{app}/",
                $"/{app}/feed.xml",
                items)
            .Render();
    }

    /// <summary>Holds what Atlas says about itself.</summary>
    private const string AtlasDescription =
        "A visual collection of Uzbekistan textile objects, places, techniques and the stories behind them.";

    /// <summary>Holds what Wear says about itself.</summary>
    private const string WearDescription =
        "Practical dressing ideas for real occasions, with room for your own taste.";

    /// <summary>Opens the font hosts early: the app styles import fonts, and no page paints before them.</summary>
    private const string FontHosts =
        "<link rel=\"preconnect\" href=\"https://fonts.googleapis.com\">"
        + "<link rel=\"preconnect\" href=\"https://fonts.gstatic.com\" crossorigin>";

    /// <summary>Links a tag to its page, or prints it as text where the app has none.</summary>
    private static string TagLabel(Model m, string app, string axis, string tag)
    {
        var token = Token(tag);
        return TagName(m.Documents, app, axis, token) is not null
            ? $"<a class=\"tag\" href=\"/{app}/{axis}/{E(token)}/\">{E(tag)}</a>"
            : $"<span class=\"tag\">{E(tag)}</span>";
    }

    private static string Start(
        Model m,
        string app,
        string title,
        string description,
        string path,
        bool isIndexable = true,
        ArticleDocument? story = null,
        CatalogueProduct? product = null)
    {
        var origin = !m.Preview && isIndexable ? m.Settings.BaseUrl : null;
        var alternates = app == "catalogue" && origin is not null ? CatalogueAlternates(m, origin) : "";
        if (app == "catalogue") path = CatalogueLocaleUrl(path, m.Locale);
        var robots =
            m.Preview || m.Settings.NoIndex || !isIndexable
                ? "<meta name=\"robots\" content=\"noindex,nofollow\">"
                : "";
        var canonical = origin is null ? "" : $"<link rel=\"canonical\" href=\"{E(origin + path)}\">";
        var nav = app switch
        {
            "atlas" =>
                "<a href=\"/atlas/gallery/\">Textile gallery</a><a href=\"/atlas/stories/\">Stories</a><a "
                    + "href=\"/atlas/about/\">About the atlas</a>",
            "wear" => "<a href=\"/wear/guides/\">All guides</a><a href=\"/wear/#occasions\">Find your occasion</a>",
            _ =>
                "<a href=\"/catalogue/#catalogues\">Catalogues</a><a href=\"/catalogue/#pieces\">The pieces</a>"
                    + (m.Edition is {} edition ? $"<a href=\"{EditionPath(edition)}\">The catalogue</a>" : "")
                    + "<a href=\"/wear/\">Ways to wear</a>",
        };
        return $"<!doctype html><html lang=\"en\" class=\"{app}\" "
            + $"data-content-locale=\"{(app == "catalogue" ? m.Locale : "en")}\"><head><meta charset=\"utf-8\"><meta "
            + $"name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>{E(title)} — "
            + $"{Title(app)}</title><meta name=\"description\" content=\"{E(description)}\">{robots}{canonical}"
            + $"{alternates}{FeedLink(app)}"
            + Metadata(m, app, title, description, origin, path, story, product).Render()
            + $"{Icon(app)}{FontHosts}"
            + $"<link rel=\"stylesheet\" href=\"{SiteTheme.BootSplash.At($"/{app}/boot-splash.css")}\">"
            + "<link "
            + $"rel=\"stylesheet\" href=\"{SiteTheme.Apps.At($"/{app}/site.css")}\"><script "
            + $"src=\"{SiteTheme.AppsScript.At($"/{app}/site.js")}\" defer></script></head>"
            + $"<body class=\"publication {app}\"><a class=\"skip\" href=\"#main\">Skip to content</a>" +
            (m.Preview
                ? "<div class=\"preview-notice\" role=\"status\">Editorial preview · includes unpublished "
                    + "drafts · not a public edition</div>"
                : "") +
            $"<header class=\"mast\"><a class=\"wordmark\" href=\"/{app}/\">{Title(app)}<span>by Ocharo</span>"
                + $"{BuildVersion.Badge}</a><nav aria-label=\"Main navigation\">{nav}</nav><a class=\"parent-link\" "
                + $"href=\"/\">Ocharo Blog ↗</a></header>"
                + (app == "catalogue"
                    ? CatalogueLanguageNavigation(
                        m,
                        path.StartsWith("/catalogue/collections/", StringComparison.Ordinal)
                            ? path.Split("/pages/", 2)[0].Split('?')[0].TrimEnd('/') + "/"
                            : "/catalogue/")
                    : "");
    }

    /// <summary>Describes a page to search engines and link previews; one without an image shows the hero.</summary>
    private static PageMetadata Metadata(
        Model m,
        string app,
        string title,
        string description,
        string? origin,
        string path,
        ArticleDocument? story,
        CatalogueProduct? product)
    {
        var url = origin is null ? null : origin + path;
        var photographs = product is null ? [] : Photographs(product).Select(image => image.Url).ToList();
        var stored = story?.Cover?.MediaSha256 ?? m.Settings.HeroSha256;
        var image = photographs.FirstOrDefault()
            ?? (origin is null || stored is null ? null : origin + m.Images.Url(stored));
        var data = url is null
            ? null
            : story is not null
                ? StructuredData.Article(story, url, story.Cover is null ? null : image, UpdatedAt(m, story))
                : product is not null ? StructuredData.Product(product, url, photographs) : null;
        return new PageMetadata(title, description, Title(app), app == "catalogue" ? m.Locale : "en", url)
        {
            Type = story is not null ? "article" : product is not null ? "product" : "website",
            ImageUrl = m.Preview ? null : image,
            ImageAlt = product?.ImageAlt ?? product?.Name ?? story?.Cover?.Alt ?? m.Settings.HeroAlt,
            StructuredData = data,
        };
    }

    private static string FeedLink(string app)
    {
        return app is "atlas" or "wear"
            ? $"<link rel=\"alternate\" type=\"application/rss+xml\" title=\"{Title(app)}\" "
                + $"href=\"/{app}/feed.xml\">"
            : "";
    }

    private static string Icon(string app)
    {
        return app switch
        {
            "atlas" => SiteIcon.Render("f8f7f3", "a8452c"),
            "wear" => SiteIcon.Render("faf5ed", "b73742"),
            _ => SiteIcon.Render("f6f0e5", "75624c"),
        };
    }

    private static string End(Model m, string app)
    {
        var links =
            Join(m.Settings.Links.Where(l => Uri.TryCreate(l.Url, UriKind.Absolute, out var u) && u.Scheme == "https")
                .Select(l =>
                    $"<a href=\"{E(l.Url)}\" target=\"_blank\" rel=\"noopener noreferrer\">{E(l.Label)} ↗</a>"));
        var admin = app == "catalogue" && !m.Preview && !m.IsStaticExport && m.CatalogueAdminUrl is {} url
            ? $"<a class=\"catalogue-admin\" href=\"{E(url)}\" rel=\"nofollow\">Catalogue admin</a>" : "";
        return $"<footer class=\"foot\"><div><strong>Ocharo</strong><p>Cloth, culture, and the lives we wear them "
            + $"in.</p></div><nav aria-label=\"Explore Ocharo\"><a href=\"/atlas/\">Atlas</a><a href=\"/wear/\">"
            + $"Wear</a><a href=\"/\">Blog</a><a href=\"/catalogue/\">Catalogue</a>"
            + (app is "atlas" or "wear" ? $"<a href=\"/{app}/feed.xml\">RSS</a>" : "")
            + "</nav><div class=\"channels\">"
            + $"{links}{admin}</div><small>{E(m.Settings.EditionNote)}</small></footer></body></html>";
    }
    private static string Empty(string title, string body) =>
        $"<section class=\"empty\"><span class=\"eyebrow\">A considered collection</span><h2>{E(title)}</h2><p>"
            + $"{E(body)}</p><a href=\"/\">Explore Ocharo Blog →</a></section>";
    private static string Card(Model m, ArticleDocument d, string? reason = null)
    {
        var visual =
            d.Cover is { } cover
                ? m.Images.Tag(cover.MediaSha256, cover.Alt, CardImageWidth, "loading=\"lazy\"")
                : $"<div class=\"type-art\"><span>{E(d.Format ?? d.Kind)}</span><strong>"
                    + $"{E(d.CardPrompt ?? d.Title)}</strong><span>Ocharo {E(d.Publication)}</span></div>";
        var tags = string.Join(" ", d.Places.Concat(d.Techniques).Concat(d.Motifs).Concat(d.Occasions));
        return $"<article class=\"editorial-card\" data-item "
            + $"data-search=\"{E(d.Title + " " + d.Excerpt + " " + tags)}\" "
            + $"data-places=\"{E(string.Join('|', d.Places.Select(Token)))}\" "
            + $"data-techniques=\"{E(string.Join('|', d.Techniques.Select(Token)))}\" "
            + $"data-motifs=\"{E(string.Join('|', d.Motifs.Select(Token)))}\" "
            + $"data-occasions=\"{E(string.Join('|', d.Occasions.Select(Token)))}\"><a class=\"card-visual\" "
            + $"href=\"{Publications.Path(d)}\">{visual}</a><div class=\"card-copy\"><p class=\"eyebrow\">"
            + $"{E(reason
                ?? (d.Kind == "archive"
                    ? "Archive encounter"
                    : d.Textile?.Place ?? d.Occasions.FirstOrDefault() ?? d.Format ?? "A closer look"))}"
            + $"</p><h3><a href=\"{Publications.Path(d)}\">{E(d.Title)}</a></h3><p>{E(d.Excerpt)}</p><span "
            + $"class=\"card-meta\">"
            + $"{
                (Object(d) ? E(d.Textile?.Period) : ArticleService.ReadMinutes(ArticleService.Words(d)) + " min read")}"
            + $" · {E(d.Status == ArticleStatus.Published ? "Explore" : "Draft preview")} →</span></div></article>";
    }
    private static string AtlasHome(Model m)
    {
        var docs = m.Documents.Where(d => d.Publication == "atlas").ToList();
        var objects = docs.Where(Object).ToList();
        var hero = objects.FirstOrDefault();
        var visual =
            hero?.Cover is { } c
                ? $"<a class=\"hero-object\" href=\"{Publications.Path(hero)}\">"
                    + m.Images.Tag(c.MediaSha256, c.Alt, LeadImageWidth, "fetchpriority=\"high\"")
                    + "<span>"
                    + $"{E(hero.Textile?.Place)} · {E(hero.Textile?.Period)}<br>{E(c.Caption)}</span></a>"
                : "<div class=\"atlas-title-study\" aria-hidden=\"true\">A<br>closer<br>look.</div>";
        return Start(
            m,
            "atlas",
            "Uzbekistan, told through cloth",
            AtlasDescription,
            "/atlas/") +
            $"<main id=\"main\"><section class=\"atlas-hero\"><div><p class=\"eyebrow\">A living atlas of "
                + $"Uzbekistan</p><h1>Every cloth.<br>A place.<br>A story.</h1><p class=\"deck\">Look closer at the "
                + $"colours, hands and histories woven into a textile. Begin with one object. Follow what catches "
                + $"your eye.</p><a class=\"button\" href=\"/atlas/gallery/\">Enter the textile gallery <span>"
                + $"↗</span></a></div>{visual}</section><section class=\"section\"><div class=\"section-heading\">"
                + $"<div><p class=\"eyebrow\">Start with looking</p><h2>Cloth, in context.</h2></div><a "
                + $"href=\"/atlas/gallery/\">Explore the collection →</a></div>" +
            (objects.Count == 0
                ? Empty(
                    "The collection is being prepared",
                    "Each object will arrive with its story, documented source and image credit.")
                : $"<div class=\"card-grid\">{Join(objects.Take(6).Select(d => Card(m,d)))}</div>") +
            $"</section><section class=\"statement\"><p class=\"eyebrow\">A small invitation</p><h2>Notice the "
                + $"edge.<br>Follow the thread.</h2><p>A whole cloth reveals something a pattern swatch cannot. Each "
                + $"object carries its own place, period and attribution.</p><a href=\"/atlas/about/\">How to read "
                + $"the atlas →</a></section><section class=\"section\"><div class=\"section-heading\"><h2>Stories "
                + $"behind the surface.</h2><a href=\"/atlas/stories/\">All stories →</a></div><div "
                + $"class=\"card-grid\">{Join(docs.Where(d=>!Object(d)).Take(3).Select(d=>Card(m,d)))}</div>"
                + $"</section></main>"
                + End(m,"atlas");
    }
    private static string Filters(
        IEnumerable<ArticleDocument> docs,
        string action,
        IReadOnlyDictionary<string, string> q,
        params (string Key,string Label,Func<ArticleDocument,IReadOnlyList<string>> Values)[] axes)
    {
        string Selected(string axis, string tag)
        {
            return q.GetValueOrDefault(axis) == Token(tag) ? " selected" : "";
        }

        return $"<form class=\"filters\" data-filter-form action=\"{action}\" method=\"get\"><label>Search<input "
            + $"name=\"q\" type=\"search\" value=\"{E(q.GetValueOrDefault("q"))}\" "
            + $"placeholder=\"A place, pattern or question\" autocomplete=\"off\"></label>" +
            Join(axes.Select(a=>
                $"<label>{a.Label}<select name=\"{a.Key}\"><option value=\"\">All "
                    + $"{a.Label.ToLowerInvariant()}</option>"
                    + $"{Join(docs.SelectMany(a.Values)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Order()
                        .Select(v=>$"<option value=\"{E(Token(v))}\"{Selected(a.Key,v)}>{E(v)}</option>"))}"
                    + $"</select></label>"))
                + "<button class=\"button small\" type=\"submit\">Find</button><button class=\"text-button\" "
                    + "type=\"reset\">Reset</button></form>";
    }
    private static bool Matches(ArticleDocument d, IReadOnlyDictionary<string,string> q) =>
        (!q.TryGetValue("q",out var text)
            || (d.Title+" "+d.Excerpt+" "+string.Join(
                ' ',
                d.Places.Concat(d.Techniques).Concat(d.Motifs).Concat(d.Occasions)))
                .Contains(text,StringComparison.OrdinalIgnoreCase)) &&
        new[]
        {
            ("places", d.Places),
            ("techniques",d.Techniques),
            ("motifs",d.Motifs),
            ("occasions",d.Occasions)
        }.All(a=>!q.TryGetValue(a.Item1,out var value)||value.Length==0||a.Item2.Any(v=>Token(v)==value));

    /// <summary>Writes a tag page's title and description.</summary>
    private static (string Title, string Description) TagCopy(TagPage tag)
    {
        return tag.Axis switch
        {
            "places" =>
                ($"Textiles from {tag.Name}", $"Documented textiles and archival views from {tag.Name}, with sources."),
            "techniques" =>
                ($"{tag.Name} textiles", $"Documented textiles made with {tag.Name}, with their places and sources."),
            "motifs" =>
                ($"The {tag.Name} motif", $"Documented textiles that show the {tag.Name} motif, with their sources."),
            _ =>
                (
                    $"What to wear: {tag.Name}",
                    $"Practical dressing ideas for {tag.Name}, with room for your own taste."),
        };
    }

    private static string Gallery(Model m, IReadOnlyDictionary<string,string> q, TagPage? tag = null)
    {
        var (title, description) = tag is null
            ? (
                "The textile gallery",
                "Explore documented textiles and archival views by place, technique and visible motif.")
            : TagCopy(tag);
        var all=m.Documents.Where(d=>d.Publication=="atlas"&&Object(d)).ToList();
        var found=all.Where(d=>Matches(d,q)).ToList();
        return Start(
            m,
            "atlas",
            title,
            description,
            tag is null ? "/atlas/gallery/" : $"/atlas/{tag.Axis}/{tag.Token}/")
            + $"<main id=\"main\" class=\"section collection\"><p class=\"eyebrow\">Look first. Then follow the "
                + $"story.</p><h1>{E(title)}<span class=\"period\">.</span></h1><p class=\"deck\">Whole "
                + $"objects, close observations, and the context that makes them more than a pattern.</p>"
            + Filters(
                all,
                "/atlas/gallery/",
                q,
                ("places","Places",d=>d.Places),
                ("techniques","Techniques",d=>d.Techniques),
                ("motifs","Motifs",d=>d.Motifs))
            + $"<p class=\"result-count\" aria-live=\"polite\" data-count>{found.Count} of {all.Count} objects "
                + $"and archive views</p><div class=\"card-grid\" data-filter-grid>"
                + $"{Join(all.Select(d=>Card(m,d)))}</div><p class=\"empty filter-empty\" "
                + $"data-empty{(found.Count>0?" hidden":"")}>No objects match these choices. Try another place or "
                + $"reset the filters.</p><noscript><style>[data-filter-grid]{{display:none}}</style><div "
                + $"class=\"card-grid\">{Join(found.Select(d=>Card(m,d)))}</div></noscript></main>"+End(
                m,
                "atlas");
    }
    private static string WearHome(Model m,IReadOnlyDictionary<string,string> q, TagPage? tag = null)
    {
        var (title, description) = tag is null ? ("A wardrobe for the life you have", WearDescription) : TagCopy(tag);
        var all=m.Documents.Where(d=>d.Publication=="wear").ToList();var found=all.Where(d=>Matches(d,q)).ToList();
        return Start(
            m,
            "wear",
            title,
            description,
            tag is null ? "/wear/" : $"/wear/{tag.Axis}/{tag.Token}/")
            + $"<main id=\"main\"><section class=\"wear-hero\"><p class=\"eyebrow\">Good clothes. Real plans.</p>"
                + $"<h1>What are<br>you dressing <em>for?</em></h1><p class=\"deck\">The invitation is a starting "
                + $"point. Find an idea that works when you sit down, walk out, and stay a little longer.</p><a "
                + $"class=\"button\" href=\"#occasions\">Find your moment ↓</a><span class=\"wear-note\">Wear it "
                + $"your way.</span></section><section id=\"occasions\" class=\"section\"><div "
                + $"class=\"section-heading\"><h2>Begin with the occasion.</h2><span>Useful ideas, no dress-code "
                + $"panic.</span></div>"+Filters(
                all,
                "/wear/",
                q,
                (
                    "occasions",
                    "Occasions",
                    d=>
                        d.Occasions))
                        + $"<p class=\"result-count\" aria-live=\"polite\" data-count>{found.Count} guides</p>"
                            + $"<div class=\"card-grid\" data-filter-grid>{Join(all.Select(d=>Card(m,d)))}</div><p "
                            + $"class=\"empty filter-empty\" data-empty{(found.Count>0?" hidden":"")}>Guides are "
                            + $"being prepared for this occasion. Browse all guides or reset your choices.</p>"
                            + $"<noscript><style>[data-filter-grid]{{display:none}}</style><div class=\"card-grid\">"
                            + $"{Join(found.Select(d=>Card(m,d)))}</div></noscript></section><section "
                            + $"class=\"statement\"><p class=\"eyebrow\">Clothes are allowed a second life</p><h2>A "
                            + $"special piece.<br>An ordinary Tuesday.</h2><p>Try the idea with something you "
                            + $"already own. When you want to explore a new piece, the catalogue is nearby.</p><a "
                            + $"href=\"/catalogue/\">Explore Ocharo pieces →</a></section></main>"+End(
                            m,
                            "wear");
    }
    private static string StoryIndex(Model m,string app)
    {
        var docs=m.Documents.Where(d=>d.Publication==app&&!Object(d)).ToList();
        return Start(
            m,
            app,
            app=="atlas"?"Stories behind the cloth":"All wearing guides",
            "Stories and useful questions, chosen for a closer look.",
            $"/{app}/{(app=="atlas"?"stories":"guides")}/")
            + $"<main id=\"main\" class=\"section collection\"><p class=\"eyebrow\">"
                + $"{(app=="atlas"?"The reading room":"Ideas for real life")}</p><h1>"
                + $"{(app=="atlas"?"Stories behind the cloth.":"A little help getting dressed.")}</h1><div "
                + $"class=\"card-grid\">{Join(docs.Select(d=>Card(m,d)))}</div>"+(
                docs.Count==0?Empty(
                    "The next story is taking shape",
                    "Explore Ocharo Blog while our editors prepare this collection."):"")+"</main>"+End(m,app);
    }
    private static string Detail(Model m,ArticleDocument d)
    {
        var app=d.Publication;
        var image=
            d.Cover is { } c
                ? $"<figure class=\"object-image\"><a href=\"{E(m.Images.Url(c.MediaSha256))}\" target=\"_blank\" "
                + $"rel=\"noopener\" aria-label=\"Open full image\">"
                + m.Images.Tag(c.MediaSha256, c.Alt, LeadImageWidth, "fetchpriority=\"high\"")
                + $"</a><figcaption>{E(c.Caption)} <span>Open image to look closer ↗</span></figcaption></figure>":"";
        var facts=
            d.Textile is { } t?$"<dl class=\"facts\">"
                + $"{Join(new[]
                    {
                        ("Place",t.Place),
                        ("Period",t.Period),
                        ("Material",t.Materials),
                        ("Technique",t.Technique),
                        ("Dimensions",t.Dimensions),
                        ("Maker",t.Maker),
                        ("Collection",t.Collection),
                        ("Object record",t.ObjectId)
                    }.Where(x=>!string.IsNullOrWhiteSpace(x.Item2))
                        .Select(x=>$"<div><dt>{x.Item1}</dt><dd>{E(x.Item2)}</dd></div>"))}"
                + $"</dl><p class=\"attribution-note\">{E(t.AttributionNote)}</p>":"";
        var credit=
            d.ImageProvenance is { } evidence?$"<aside class=\"image-credit\"><strong>"
                + $"{(evidence.Kind=="creative-visualization"?"Creative visualization":"Image record")}</strong><p>"
                + $"{E(evidence.Credit)}</p><p>{E(evidence.Rights)}</p><a href=\"{E(evidence.SourceUrl)}\" "
                + $"target=\"_blank\" rel=\"noopener noreferrer\">Original collection record ↗</a></aside>":"";
        var body=
            Join(d.Sections.Select((s,i)=>
                $"<section id=\"section-{i+1}\"><h2>{E(s.Heading)}</h2>"
                    + $"{ArticleFormatting.Render(s)}"
                    + $"{(s.List is {Count:>0}?$"<ul>{Join(s.List.Select(v=>$"<li>{E(v)}</li>"))}</ul>":"")}"
                    + $"{(s.SourceIndexes is {Count:>0}?$"<p class=\"inline-sources\">Sources: "
                        + $"{Join(s.SourceIndexes.Where(x=>x>=0&&x<d.Sources.Count)
                            .Select(x=>$"<a href=\"#source-{x+1}\">{x+1}</a> "))}"
                        + $"</p>":"")}"
                    + $"</section>"));
        var linked=
            m.Documents.Where(x=>
                d.TextileSlugs.Contains(x.Slug)||Object(d)&&x.TextileSlugs.Contains(d.Slug)||d.RelatedSlugs.Contains(
                    x.Slug))
                .Where(x=>x.Slug!=d.Slug)
                .DistinctBy(x=>x.Slug)
                .ToList();
        var tags=
            Join(new[] { "places", "techniques", "motifs", "occasions" }
                .SelectMany(axis => Tags(d, axis).Select(tag => TagLabel(m, app, axis, tag))));
        var pieces=m.Products.Where(p=>d.ProductIds.Contains(p.Id)).ToList();
        return Start(
            m,
            app,
            d.SeoTitle??d.Title,
            d.SeoDescription??d.Excerpt??"",
            Publications.Path(d),
            story: d)+$"<main id=\"main\"><article class=\"detail\"><a class=\"back\" href=\"/{app}/\">← "
                    + $"{Title(app)}</a><header class=\"article-head\"><p class=\"eyebrow\">{E(d.Format??d.Kind)} · "
                    + $"{ArticleService.ReadMinutes(ArticleService.Words(d))} min read</p><h1>{E(d.Title)}</h1><p "
                    + $"class=\"deck\">{E(d.Excerpt)}</p><div class=\"tags\">{tags}</div></header><div "
                    + $"class=\"{(Object(d)?"object-layout":"story-layout")}\"><div>{image}{credit}</div><div>"
                    + $"{facts}<div class=\"prose\"><p class=\"lead\">{E(d.Intro)}</p>"
                    + $"{body}"
                    + $"{(
                        d.Takeaway is{} take
                            ? $"<aside class=\"takeaway\"><span class=\"eyebrow\">Take this with you</span><p>"
                            + $"{E(take)}</p></aside>":"")}"
                    + $"{(
                        d.ClosingQuestion is{} question
                            ? $"<section><h2>One question to keep</h2><p>{E(question)}</p></section>"
                            : "")}"
                    + $"<section class=\"sources\"><h2>Sources &amp; credits</h2><ol>"
                    + $"{Join(d.Sources.Select((s,i)=>
                        $"<li id=\"source-{i+1}\"><a href=\"{E(s.Url)}\" target=\"_blank\" rel=\"noopener "
                            + $"noreferrer\">{E(s.Label)} ↗</a><p>{E(s.Supports)}</p></li>"))}"
                    + $"</ol></section></div></div></div></article>"+
            (linked.Count>0?$"<section class=\"section\"><div class=\"section-heading\"><h2>"
                + $"{(Object(d)?"Follow this object's story":"Textiles and stories connected to this page")}</h2>"
                + $"</div><div class=\"card-grid\">{Join(linked.Select(x=>Card(m,x)))}</div></section>":"")+
            (
                pieces.Count>0
                    ? $"<section class=\"section\"><h2>Contemporary pieces to explore</h2><p>Ocharo products are "
                    + $"shown separately from the historical objects above.</p><div class=\"product-grid\">"
                    + $"{Join(pieces.Select(piece => ProductCard(m, piece)))}</div></section>":"")+"</main>"+End(m,app);
    }
    private static string About(Model m)=>
        Start(
            m,
            "atlas",
            "A closer look, with context",
            "How Ocharo Atlas connects an object, its documented facts and its story.",
            "/atlas/about/")+"<main id=\"main\" class=\"section narrow\"><p class=\"eyebrow\">About the atlas</p><h1>A "
                + "beautiful surface.<br>A specific history.</h1><div class=\"prose\"><p>Ocharo Atlas is a growing "
                + "editorial collection focused on Uzbekistan's textile culture. Each entry begins with an "
                + "identifiable object, an archival image, or a documented process.</p><h2>Look, read, follow.</h2>"
                + "<p>Start in the gallery. Open a whole object, explore its details, then follow a place, technique "
                + "or story. Pattern names and visual descriptions are invitations to look; they are not universal "
                + "symbol definitions.</p><h2>Keep the evidence close.</h2><p>Every published object includes the "
                + "collection record, image credit, rights statement and the limits of its attribution. Unknown "
                + "makers and uncertain places remain unknown or attributed. Historical records do not certify the "
                + "materials of a contemporary garment.</p><h2>A living practice.</h2><p>The collection can grow "
                + "through original reporting, named makers and carefully sourced objects. Ocharo's contemporary "
                + "catalogue remains a separate experience, connected where it helps the reader.</p><a "
                + "class=\"button\" href=\"/atlas/gallery/\">Return to the gallery →</a></div></main>"+End(
                m,
                "atlas");

    private static string ProductCard(Model m, CatalogueProduct p)=>
        $"<article class=\"product-card\" data-item data-search=\"{E(p.Name+" "+p.Fabric+" "+p.Category)}\"><a "
            + $"class=\"product-visual\" href=\"{ProductPath(p)}\">"
            + $"{(
                p.ImageUrl is{} url
                    ? $"<img src=\"{E(p.PreviewUrl??url)}\" alt=\"{E(p.ImageAlt??p.Name)}\""
                        + $"{Size(p.Images?.FirstOrDefault())} loading=\"lazy\">"
                    : "<span>Image being prepared</span>")}"
            + $"</a><div><p class=\"eyebrow\">{E(p.Category??p.GarmentName)}</p><h3 {ContentLanguage(m)}><a "
            + $"href=\"{ProductPath(p)}\">{E(p.Name)}</a></h3><p {ContentLanguage(m)}>{E(p.Fabric)}</p><p "
            + $"class=\"price\">{Price(p)}</p>"
            + $"{
                (p.ImageKind is "visualization" or "creative-visualization"
                    ? "<small>Creative visualization</small>"
                    : "")}"
            + $"</div></article>";

    /// <summary>Lists a piece's photographs, the first one leading.</summary>
    private static IReadOnlyList<CatalogueImage> Photographs(CatalogueProduct p)
    {
        if (p.Images is { Count: > 0 } images) return images;

        return p.ImageUrl is { } url
            ? [new CatalogueImage(url, p.ImageAlt ?? p.Name, p.ImageKind, p.ImageCredit, p.ImageRights)]
            : [];
    }

    /// <summary>Writes a photograph's own proportions, when the feed tells them.</summary>
    private static string Size(CatalogueImage? image)
    {
        return image is { Width: { } width, Height: { } height }
            ? string.Create(CultureInfo.InvariantCulture, $" width=\"{width}\" height=\"{height}\"")
            : "";
    }

    private static string Price(CatalogueProduct p)=>
        p.PriceAmount is{} amount&&p.Currency is{} currency?E(amount.ToString(
            "N0",
            CultureInfo.InvariantCulture)+" "+currency):p.RetailPrice is{} retail?E(retail.ToString(
                "N0",
                CultureInfo.InvariantCulture)+" UZS"):"Price on enquiry";
    private static string Product(Model m,CatalogueProduct p)
    {
        var channels=
            Join(m.Settings.Links.Take(2)
                .Select(l=>
                    $"<a class=\"button\" href=\"{E(l.Url)}\" target=\"_blank\" rel=\"noopener noreferrer\">"
                        + $"{E(l.Label)} ↗</a>"));
        var images=Photographs(p);
        var stories=
            m.Documents.Where(d=>d.ProductIds.Contains(p.Id)&&d.Publication is "wear" or "blog").Take(3).ToList();
        return Start(
            m,
            "catalogue",
            p.Name,
            p.Description??p.Fabric??"Ocharo piece",
            ProductPath(p),
            product: p)+$"<main id=\"main\" class=\"section\"><a class=\"back\" href=\"/catalogue/\">← All pieces</a>"
                    + $"<article class=\"product-detail\"><div class=\"product-images\">"
                    + $"{Join(images.Select(
                        i=>
                            $"<figure><img src=\"{E(i.Url)}\" alt=\"{E(i.Alt)}\"{Size(i)}><figcaption>"
                                + $"{(i.Kind is "visualization"
                                    or "creative-visualization"?"Creative visualization · ":"")}"
                                + $"{E(i.Credit)}</figcaption></figure>"))}"
                    + $"</div><div><p class=\"eyebrow\">{E(p.Category??p.GarmentName)}</p><h1 {ContentLanguage(m)}>"
                    + $"{E(p.Name)}</h1><p class=\"price\">{Price(p)}</p><p class=\"deck\" {ContentLanguage(m)}>"
                    + $"{E(p.Description)}</p><dl class=\"facts\"><div><dt>Material</dt><dd>"
                    + $"{E(p.Fabric??"Ask Ocharo for the confirmed composition")}</dd></div><div><dt>"
                    + $"Availability</dt><dd>{E(p.Availability??"Confirm with Ocharo")}</dd></div><div><dt>Sizes</dt>"
                    + $"<dd>{E(p.Sizes is{Count:>0}?string.Join(", ",p.Sizes):"Ask about measurements")}</dd></div>"
                    + $"</dl>{ProductEditionLinks(m,p)}<div class=\"enquiry\" id=\"enquiry\">"
                    + $"<h2>Make it a conversation.</h2><p>Ask "
                    + $"about this piece, its measurements and current availability. Mention <strong>"
                    + $"{E(p.Name)}</strong>.</p>{channels}{Enquiry(m,p)}<button class=\"text-button\" "
                    + $"data-copy=\""
                    + $"{E($"Hello Ocharo, I would like to ask about {p.Name} (reference {p.Id}). Could you confirm "
                        + $"availability and measurements?")}"
                    + $"\">Copy enquiry text</button><span class=\"copy-status\" role=\"status\"></span></div></div>"
                    + $"</article>"+(
            stories.Count>0?$"<section><h2>Ideas for this piece</h2><div class=\"card-grid\">"
                + $"{Join(stories.Select(d=>Card(m,d)))}</div></section>":"")+"</main>"+End(m,"catalogue");
    }
}
