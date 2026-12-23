using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using OcharoBlog.Application.Blog.Enums;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Serves the public site from live data, renders previews, and exports a static copy.</summary>
public sealed partial class SiteService(
    IBlogRepository repository,
    TopicService topics,
    SiteSettingsService settings,
    ICatalogueFeed catalogue,
    IBrandKit brand,
    IMediaStore media,
    IMemoryCache cache,
    TimeProvider time,
    ILogger<SiteService> logger)
{
    /// <summary>Holds how long a brand logo the media store refused is left alone.</summary>
    private static readonly TimeSpan RefusedLogoLifetime = TimeSpan.FromMinutes(1);

    /// <summary>Gets the site settings with the published brand's logo and links over the blog's own.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The settings public pages show.</returns>
    public async Task<SiteSettings> GetSettingsAsync(CancellationToken ct)
    {
        var kit = await brand.GetAsync(ct);
        return await BrandedAsync((await settings.GetAsync(ct)).Settings, kit, ct);
    }

    /// <summary>Reads the published journal stories of every language, the newest first.</summary>
    private async Task<SiteStories> GetEditionsAsync(CancellationToken ct)
    {
        return SiteStories.From(await repository.GetPublishedArticlesAsync("blog", null, ct));
    }

    /// <summary>Finds the current address of a published story that left the address asked for.</summary>
    /// <param name="slug">The former address segment.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The redirect; none when no published story ever held the address.</returns>
    internal async Task<SitePage?> FindMovedAsync(string slug, CancellationToken ct)
    {
        return await repository.FindPublishedArticleByFormerSlugAsync(slug, ct) is { } story
            ? SitePage.Moved(Publications.Path(BlogJson.Read<ArticleDocument>(story.Json)))
            : null;
    }

    /// <summary>Lists the journal's pages in every published language.</summary>
    /// <param name="ct">The cancellation token.</param>
    internal async Task<IReadOnlyList<SitemapEntry>> GetSitemapAsync(CancellationToken ct)
    {
        var editions = await GetEditionsAsync(ct);
        return SitemapOf(editions, await topics.ListAsync(ct), PublishedLanguages(editions.Documents));
    }

    private static List<SitemapEntry> SitemapOf(
        SiteStories editions,
        IReadOnlyList<TopicDocument> sections,
        IReadOnlyList<string> languages)
    {
        DateTimeOffset? Latest(Func<ArticleDocument, bool> shown)
        {
            return editions.Documents.Where(shown).Max(story => (DateTimeOffset?)editions.UpdatedAt[story.Slug]);
        }

        var entries = new List<SitemapEntry>();
        foreach (var language in languages)
        {
            var prefix = SiteLanguages.Prefix(language);
            var latest = Latest(story => story.Language == language);
            entries.Add(new SitemapEntry($"{prefix}/", latest));
            entries.Add(new SitemapEntry($"{prefix}/journal/", latest));
            entries.AddRange(sections.Select(topic => new SitemapEntry(
                $"{prefix}/topics/{topic.Key}/",
                Latest(story => story.Language == language && story.Topic == topic.Key))));
        }

        entries.AddRange(editions.Documents.Select(story =>
            new SitemapEntry(SiteRenderer.StoryLink(story), editions.UpdatedAt[story.Slug])));
        return entries;
    }

    private static List<string> PublishedLanguages(IReadOnlyList<ArticleDocument> editions)
    {
        return SiteLanguages.All.Where(l => l == "en" || editions.Any(s => s.Language == l)).ToList();
    }

    /// <summary>Builds everything a render needs.</summary>
    /// <param name="editions">The published stories of every language.</param>
    /// <param name="language">The language the pages render in.</param>
    /// <param name="shown">The stories rendered in full, whose pieces the catalogue is read for.</param>
    /// <param name="mediaUrl">Names a stored image's copy at a width.</param>
    /// <param name="live">Whether a live page renders; an export reads the release afresh and shows no badge.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The model the renderer reads.</returns>
    private async Task<SiteModel> BuildModelAsync(
        SiteStories editions,
        string language,
        IEnumerable<ArticleDocument> shown,
        Func<string, int, string> mediaUrl,
        bool live,
        CancellationToken ct)
    {
        // Both answer over HTTP, so they read together; the database reads below share one context and cannot.
        var kitRead = brand.GetAsync(ct);
        var releaseRead = ReadReleaseAsync(shown, language, live, ct);
        await Task.WhenAll(kitRead, releaseRead);
        var kit = await kitRead;
        var release = await releaseRead;

        var badge = live && kit?.Event is { } ev && ev.EndsAt > time.GetUtcNow() ? ev : null;
        var branded = await BrandedAsync((await settings.GetAsync(ct)).Settings, kit, ct);
        var documents = editions.Documents;
        var covers = editions.Covers().Concat(shown.Select(s => s.Cover?.MediaSha256).OfType<string>());
        return new SiteModel(
            branded,
            await topics.ListAsync(ct),
            documents.Where(s => s.Language == language).ToList(),
            release.Products.ToDictionary(p => p.Id),
            await GetImagesAsync(branded, covers, mediaUrl, ct),
            language,
            documents,
            PublishedLanguages(documents),
            badge,
            release.Status,
            editions.UpdatedAt);
    }

    /// <summary>Reads the sizes of the images a render may show: the settings' own and the covers given.</summary>
    /// <param name="site">The settings the pages show.</param>
    /// <param name="covers">The covers' SHA-256 values.</param>
    /// <param name="mediaUrl">Names a stored image's copy at a width.</param>
    /// <param name="ct">The cancellation token.</param>
    internal async Task<SiteImages> GetImagesAsync(
        SiteSettings site,
        IEnumerable<string> covers,
        Func<string, int, string> mediaUrl,
        CancellationToken ct)
    {
        var shown = covers.Concat(new[] { site.LogoSha256, site.HeroSha256, site.BandSha256 }.OfType<string>());
        var records = await repository.GetMediaBySha256Async(shown.ToHashSet(StringComparer.Ordinal), ct);
        return new SiteImages(records.ToDictionary(r => r.Sha256, StringComparer.Ordinal), mediaUrl);
    }

    /// <summary>Reads the release for the pieces of the stories shown; none is read when they name no piece.</summary>
    private Task<CatalogueSnapshot> ReadReleaseAsync(
        IEnumerable<ArticleDocument> shown,
        string language,
        bool live,
        CancellationToken ct)
    {
        if (!shown.Any(s => s.ProductIds.Count > 0)) return Task.FromResult(new CatalogueSnapshot([]));

        return live ? catalogue.GetRecentCatalogueAsync(language, ct) : catalogue.GetCatalogueAsync(ct, language);
    }

    /// <summary>Puts the published brand's logo and links over the settings; without a kit they stay.</summary>
    private async Task<SiteSettings> BrandedAsync(SiteSettings site, BrandSnapshot? snapshot, CancellationToken ct)
    {
        if (snapshot is not { } kit) return site;
        return site with
        {
            LogoSha256 = await BrandLogoAsync(kit, ct) ?? site.LogoSha256,
            Links = kit.Links.Count > 0 ? kit.Links : site.Links
        };
    }

    /// <summary>Finds the brand logo's SHA-256 once the media index holds it; none when it cannot.</summary>
    private async Task<string?> BrandLogoAsync(BrandSnapshot kit, CancellationToken ct)
    {
        if (kit.LogoSha256 is not { } sha) return null;
        var refusedKey = $"editorial.site.refused-logo.{sha}";
        if (cache.TryGetValue(refusedKey, out _)) return null;
        try
        {
            return await IndexLogoAsync(kit, sha, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Any failure here costs the page its new logo only, and is not repeated on every page meanwhile.
            cache.Set(refusedKey, true, RefusedLogoLifetime);
            LogBrandLogoRefused(sha, e.GetType().Name);
            return null;
        }
    }

    /// <summary>References the logo's WoD Files file, else copies its bytes; none when neither is offered.</summary>
    private async Task<string?> IndexLogoAsync(BrandSnapshot kit, string sha, CancellationToken ct)
    {
        var name = $"ocharo-logo-r{kit.Release}.png";
        if (kit.LogoFileId is { } fileId && await media.ReferenceAsync(sha, fileId, name, ct) is not null) return sha;
        if (await repository.FindMediaAsync(sha, ct) is not null) return sha;
        if (kit.LogoUrl is not { } url || await brand.DownloadAsync(url, ct) is not { } bytes) return null;
        return (await media.StoreAsync(bytes, name, ct)).ValueOrThrow().Sha256;
    }

    /// <summary>Renders a public path; one nothing answers gets the not-found page.</summary>
    /// <param name="path">The request path.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The page, its status telling a found path from a missing one.</returns>
    public async Task<SitePage> RenderAsync(string path, CancellationToken ct)
    {
        var segments = Segments(path);
        switch (segments)
        {
            case ["site.css"]:
                return SiteTheme.Blog.ToPage();
            case ["boot-splash.css"]:
                return SiteTheme.BootSplash.ToPage();
            case ["robots.txt"]:
                var site = (await settings.GetAsync(ct)).Settings;
                return new SitePage(SiteRenderer.Robots(site), "text/plain; charset=utf-8");
        }

        var editions = await GetEditionsAsync(ct);
        var language = EditionLanguage(segments, editions.Documents);
        var page = language == "en" ? segments : segments[1..];
        ArticleDocument? story = null;
        if (page is ["journal", var slug])
        {
            story = editions.Documents.FirstOrDefault(s => s.Language == language && s.Slug == slug);
            if (story is null && await FindMovedAsync(slug, ct) is { } moved) return moved;
        }

        var model = await BuildModelAsync(editions, language, story is null ? [] : [story], LiveMedia, true, ct);
        var renderer = new SiteRenderer(model);

        return page switch
        {
            [] => Html(renderer.Home()),
            ["journal"] => Html(renderer.Archive()),
            ["journal", _] when story is not null => Html(renderer.Article(story)),
            ["topics", var key] when renderer.Topic(key) is { } topic => Html(topic),
            ["feed.xml"] => new SitePage(renderer.Feed(), "application/rss+xml; charset=utf-8"),
            _ => Missing(renderer),
        };
    }

    /// <summary>Renders the not-found page in the published edition a path names, else in English.</summary>
    /// <param name="path">The path no page answered.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The not-found page.</returns>
    public async Task<SitePage> NotFoundAsync(string path, CancellationToken ct)
    {
        var editions = await GetEditionsAsync(ct);
        var language = EditionLanguage(Segments(path), editions.Documents);
        return Missing(new SiteRenderer(await BuildModelAsync(editions, language, [], LiveMedia, true, ct)));
    }

    /// <summary>Renders any story (draft, scheduled, archived) as a non-indexed preview.</summary>
    public async Task<Result<string>> PreviewAsync(Guid id, CancellationToken ct)
    {
        if (await repository.FindArticleAsync(id, ct) is not { } record)
            return Result<string>.Fail(BlogErrors.NotFound("Story"));
        var story = BlogJson.Read<ArticleDocument>(record.Json);
        var editions = await GetEditionsAsync(ct);
        var model = await BuildModelAsync(editions, story.Language, [story], LiveMedia, true, ct);
        return Result<string>.Ok(new SiteRenderer(model)
            .Article(story, preview: record.Status != ArticleStatus.Published));
    }

    /// <summary>Exports a static copy of the published site with every image its pages show.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The zip archive, or the refusal of an export that would come out incomplete.</returns>
    public async Task<Result<Stream>> ExportAsync(CancellationToken ct)
    {
        var used = new ExportedImages();
        var productImages = new Dictionary<string, CatalogueProduct>();
        SiteModel Localize(SiteModel source)
        {
            var shown = source.Stories.SelectMany(s => s.ProductIds).ToHashSet(StringComparer.Ordinal);
            return source with
            {
                Products = source.Products.Where(p => shown.Contains(p.Key)).ToDictionary(p => p.Key, p =>
                {
                    if (p.Value.PreviewUrl is null) return p.Value;
                    var local = $"/media/products/{p.Key}.webp";
                    productImages[local.TrimStart('/')] = p.Value;
                    return p.Value with { PreviewUrl = local, ImageUrl = local };
                }),
            };
        }

        var editions = await GetEditionsAsync(ct);
        var models = new List<SiteModel>();
        foreach (var language in PublishedLanguages(editions.Documents))
        {
            var stories = editions.Documents.Where(s => s.Language == language);
            var model = await BuildModelAsync(editions, language, stories, used.Address, false, ct);
            if (model.CatalogueStatus == CatalogueReleaseStatus.Unavailable)
                return Result<Stream>.Fail(ExportErrors.CatalogueUnavailable());
            models.Add(Localize(model));
        }

        await using var archive = new SiteArchive();
        foreach (var localized in models)
        {
            var renderer = new SiteRenderer(localized);
            var folder = localized.Language == "en" ? "" : localized.Language + "/";
            await archive.AddTextAsync($"{folder}index.html", renderer.Home(), ct);
            await archive.AddTextAsync($"{folder}journal/index.html", renderer.Archive(), ct);
            foreach (var topic in localized.Topics)
                await archive.AddTextAsync($"{folder}topics/{topic.Key}/index.html", renderer.Topic(topic.Key)!, ct);
            foreach (var story in localized.Stories)
                await archive.AddTextAsync($"{folder}journal/{story.Slug}/index.html", renderer.Article(story), ct);
            await archive.AddTextAsync($"{folder}feed.xml", renderer.Feed(), ct);
        }

        var root = models[0];
        await archive.AddTextAsync("404.html", new SiteRenderer(root).NotFound(), ct);
        if (root.Settings.BaseUrl is { } origin)
        {
            var pages = SitemapOf(editions, root.Topics, root.AvailableLanguages!);
            await archive.AddTextAsync("sitemap.xml", SitemapDocument.Render(origin, pages), ct);
        }

        await archive.AddTextAsync("robots.txt", SiteRenderer.Robots(root.Settings), ct);
        await archive.AddTextAsync("boot-splash.css", SiteTheme.BootSplash.Text, ct);
        await archive.AddTextAsync("site.css", SiteTheme.Blog.Text, ct);
        await archive.AddTextAsync("publication.json", BlogJson.Write(new
        {
            schemaVersion = 1,
            publication = "blog",
            generatedAt = time.GetUtcNow(),
            noIndex = root.Settings.NoIndex,
            baseUrl = root.Settings.BaseUrl,
        }), ct);

        if (await AddImagesAsync(archive, used, ct) is { } goneImage)
            return Result<Stream>.Fail(ExportErrors.ImageMissing(goneImage));
        var gonePiece = await archive.AddFilesAsync(
            productImages,
            (piece, token) => DownloadAsync(piece.PreviewUrl!, token),
            ct);
        if (gonePiece is not null) return Result<Stream>.Fail(ExportErrors.PieceImageMissing(gonePiece.Id));

        return Result<Stream>.Ok(await archive.CompleteAsync());
    }

    /// <summary>Adds the stored images an export's pages show; returns the SHA-256 of one no store can read.</summary>
    /// <param name="archive">The export under way.</param>
    /// <param name="images">The images its pages named.</param>
    /// <param name="ct">The cancellation token.</param>
    internal async Task<string?> AddImagesAsync(SiteArchive archive, ExportedImages images, CancellationToken ct)
    {
        var records = (await repository.GetMediaBySha256Async(images.Sha256s, ct))
            .ToDictionary(record => record.Sha256, StringComparer.Ordinal);
        if (images.Sha256s.FirstOrDefault(sha => !records.ContainsKey(sha)) is { } unknown) return unknown;

        var gone = await archive.AddFilesAsync(
            images.Files,
            (image, token) => media.ReadAsync(records[image.Sha256], image.Width, token),
            ct);
        return gone?.Sha256;
    }

    private async Task<Stream?> DownloadAsync(string url, CancellationToken ct)
    {
        return await catalogue.DownloadAsync(url, ct) is { } bytes ? new MemoryStream(bytes, false) : null;
    }

    private static string[] Segments(string path)
    {
        return path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Reads the language a path is prefixed with while its edition is published, else English.</summary>
    private static string EditionLanguage(string[] segments, IReadOnlyList<ArticleDocument> editions)
    {
        return segments is ["uz" or "ru", ..] && editions.Any(s => s.Language == segments[0]) ? segments[0] : "en";
    }

    /// <summary>Names an image's copy at a width on the live site; the widest is the plain preview.</summary>
    internal static string LiveMedia(string sha256, int width)
    {
        return width == MediaPreview.WidestWidth
            ? $"/media/{sha256}/preview"
            : $"/media/{sha256}/preview/{width}";
    }

    private static SitePage Html(string html) => new(html, "text/html; charset=utf-8");

    private static SitePage Missing(SiteRenderer renderer)
    {
        return Html(renderer.NotFound()) with { Status = SitePageStatus.NotFound };
    }

    [LoggerMessage(EventId = 2301, Level = LogLevel.Warning,
        Message = "Brand logo {MediaSha256} refused ({ExceptionType}); pages keep the settings' logo for a minute")]
    private partial void LogBrandLogoRefused(string mediaSha256, string exceptionType);
}
