using OcharoBlog.Application.Blog.Enums;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoBlog.Application.Blog.Site;

public sealed partial class PublicationSiteService
{
    /// <summary>Exports one app as a standalone tree, from published content only.</summary>
    /// <param name="publication">The app: <c>atlas</c>, <c>wear</c> or <c>catalogue</c>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="locale">The content language of a catalogue.</param>
    /// <returns>The zip archive, or the refusal of an export that would come out incomplete.</returns>
    public async Task<Result<Stream>> ExportAsync(string publication, CancellationToken ct, string locale = "en")
    {
        if (publication is not ("atlas" or "wear" or "catalogue"))
            return Result<Stream>.Fail(BlogErrors.Invalid("Unknown public app."));

        locale = CatalogueLanguages.Normalize(locale);
        var stories = SiteStories.From(await repository.GetPublishedArticlesAsync(null, "en", ct));
        stories = stories with { Documents = Ordered(stories.Documents) };
        var showsPieces = publication == "catalogue"
            || stories.Documents.Any(d => d.Publication == publication && d.ProductIds.Count > 0);
        var releaseRead = showsPieces
            ? catalogue.GetCatalogueAsync(ct, locale)
            : Task.FromResult(new CatalogueSnapshot([]));
        var images = new ExportedImages();
        var model = await BuildModelAsync(stories, releaseRead, locale, images.Address, false, ct) with
        {
            IsStaticExport = true,
        };
        if (model.CatalogueStatus == CatalogueReleaseStatus.Unavailable)
            return Result<Stream>.Fail(ExportErrors.CatalogueUnavailable());

        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        if (publication == "catalogue") model = WithLocalFiles(model, files);
        var pages = Pages(model, publication);

        await using var archive = new SiteArchive();
        await AddPagesAsync(archive, model, publication, pages, ct);
        if (await archive.AddFilesAsync(files, DownloadAsync, ct) is not null)
            return Result<Stream>.Fail(ExportErrors.EditionFileMissing());
        if (await blog.AddImagesAsync(archive, images, ct) is { } gone)
            return Result<Stream>.Fail(ExportErrors.ImageMissing(gone));

        return Result<Stream>.Ok(await archive.CompleteAsync());
    }

    /// <summary>Points every released edition at the copies the export carries, and lists what to download.</summary>
    /// <param name="model">The model the pages read.</param>
    /// <param name="files">Receives each copy's entry name with the address it is downloaded from.</param>
    private static Model WithLocalFiles(Model model, Dictionary<string, string> files)
    {
        string Copy(CatalogueEdition edition, string url, string file)
        {
            var name = $"catalogue/files/{edition.Id}/{file}";
            files[name] = url;
            return "/" + name;
        }

        CatalogueEditionPage CopyPage(CatalogueEdition edition, CatalogueEditionPage page)
        {
            var png = Copy(edition, page.PngUrl, page.Id + ".png");
            return page with { ImageUrl = png, PngUrl = png, PdfUrl = Copy(edition, page.PdfUrl, page.Id + ".pdf") };
        }

        var copied = Editions(model).ToDictionary(edition => edition.Id, edition => edition with
        {
            PdfUrl = Copy(edition, edition.PdfUrl, "catalogue.pdf"),
            Pages = edition.Pages.Select(page => CopyPage(edition, page)).ToList(),
        });
        return model with
        {
            Edition = model.Edition is { } legacy ? copied[legacy.Id] : null,
            Catalogues = model.Catalogues?
                .Select(item => item with { Pdf = item.Pdf is { } pdf ? copied[pdf.Id] : null })
                .ToList(),
        };
    }

    private async Task AddPagesAsync(
        SiteArchive archive,
        Model model,
        string publication,
        IReadOnlyList<SitemapEntry> pages,
        CancellationToken ct)
    {
        var noQuery = new Dictionary<string, string>();
        foreach (var page in pages)
        {
            if (Render(model, page.Path, noQuery) is { } html)
                await archive.AddTextAsync(page.Path.TrimStart('/') + "index.html", html, ct);
        }

        var settings = model.Settings;
        await archive.AddTextAsync("index.html", Render(model, $"/{publication}/", noQuery)!, ct);
        await archive.AddTextAsync("404.html", NotFound(model, publication), ct);
        if (publication is "atlas" or "wear")
            await archive.AddTextAsync($"{publication}/feed.xml", Feed(model, publication), ct);
        await archive.AddTextAsync($"{publication}/boot-splash.css", SiteTheme.BootSplash.Text, ct);
        await archive.AddTextAsync($"{publication}/site.css", SiteTheme.Apps.Text, ct);
        await archive.AddTextAsync($"{publication}/site.js", SiteTheme.AppsScript.Text, ct);
        if (settings.BaseUrl is { } origin)
        {
            var sitemap = SitemapDocument.Render(origin, SitemapOf(model, publication));
            await archive.AddTextAsync("sitemap.xml", sitemap, ct);
        }

        await archive.AddTextAsync("robots.txt", SiteRenderer.Robots(settings), ct);
        var isCatalogue = publication == "catalogue";
        await archive.AddTextAsync("publication.json", BlogJson.Write(new
        {
            schemaVersion = 1,
            publication,
            locale = model.Locale,
            generatedAt = time.GetUtcNow(),
            pages = pages.Count,
            noIndex = settings.NoIndex,
            baseUrl = settings.BaseUrl,
            catalogueEditionId = isCatalogue ? model.Edition?.Id : null,
            catalogueSlugs = isCatalogue ? model.Catalogues?.Select(item => item.Slug).ToArray() : null,
        }), ct);
    }

    /// <summary>Renders an app's page for an address it does not have, live or on a static host.</summary>
    private static string NotFound(Model m, string app)
    {
        const string Heading = "Page not found";
        const string Advice = "This page does not exist or has moved.";
        var html = Start(m, app, Heading, Advice, $"/{app}/", isIndexable: false)
            + $"<main id=\"main\" class=\"section narrow\"><p class=\"eyebrow\">404</p><h1>{Heading}.</h1>"
            + $"<p class=\"deck\">{Advice}</p><a class=\"button\" href=\"/{app}/\">Go to {Title(app)} →</a></main>"
            + End(m, app);
        return app == "catalogue" ? LocalizeCatalogueLinks(html, m.Locale) : html;
    }

    private async Task<Stream?> DownloadAsync(string url, CancellationToken ct)
    {
        return await catalogue.DownloadAsync(url, ct) is { } bytes ? new MemoryStream(bytes, false) : null;
    }
}
