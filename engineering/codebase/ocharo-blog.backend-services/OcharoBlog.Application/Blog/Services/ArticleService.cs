using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Domain.Blog.Constants;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;
using DetailResult = WoD.Sdk.Beta.Be.Foundation.Results.Result<OcharoBlog.Application.Blog.Models.ArticleDetail>;
using DocumentResult = WoD.Sdk.Beta.Be.Foundation.Results.Result<OcharoBlog.Domain.Blog.ArticleDocument>;
using LinksResult = WoD.Sdk.Beta.Be.Foundation.Results.Result<(
    System.Collections.Generic.IReadOnlyList<string> Related,
    System.Collections.Generic.IReadOnlyList<string> Textiles)>;
using TagsResult = WoD.Sdk.Beta.Be.Foundation.Results.Result<System.Collections.Generic.IReadOnlyList<string>>;

namespace OcharoBlog.Application.Blog.Services;

/// <summary>Story commands and queries: validation, revision-checked saves, publishing lifecycle and history. Each
/// refusal is the first check that fails, in the order the editor's input is read.</summary>
public sealed partial class ArticleService(
    IBlogRepository repository,
    TimeProvider time,
    ILogger<ArticleService> logger)
{
    /// <summary>Holds the most due stories one query of a scheduled pass reads.</summary>
    private const int DueBatchSize = 50;

    /// <summary>Holds the refusal of an edition no public page would show.</summary>
    private const string EnglishOnly = "Atlas and Wear have English pages only. Keep this story in English.";

    public async Task<IReadOnlyList<ArticleSummary>> ListAsync(
        string? status,
        string? topic,
        string? query,
        CancellationToken ct,
        string? language = null,
        string? publication = null)
    {
        var q = query?.Trim();
        return (await repository.GetArticlesAsync(ct))
            .Where(r => string.IsNullOrWhiteSpace(status) || r.Status == status)
            .Where(r => string.IsNullOrWhiteSpace(topic) || r.Topic == topic)
            .Select(r => (Record: r, Document: BlogJson.Read<ArticleDocument>(r.Json)))
            .Where(x => string.IsNullOrWhiteSpace(language) || x.Document.Language == language)
            .Where(x => string.IsNullOrWhiteSpace(publication) || x.Document.Publication == publication)
            .Where(x => string.IsNullOrEmpty(q)
                || x.Document.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.Document.Slug.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.Document.Excerpt?.Contains(q, StringComparison.OrdinalIgnoreCase) == true)
            .OrderByDescending(x => x.Record.PublishedAt ?? x.Record.PublishAt ?? x.Record.UpdatedAt)
            .Select(x => Summarize(x.Record, x.Document))
            .ToList();
    }

    public async Task<DetailResult> GetAsync(Guid id, CancellationToken ct)
    {
        return await repository.FindArticleAsync(id, ct) is { } record
            ? DetailResult.Ok(Detail(record))
            : DetailResult.Fail(BlogErrors.NotFound("Story"));
    }

    public async Task<DetailResult> CreateAsync(ArticleInput input, CancellationToken ct)
    {
        var normalized = await NormalizeAsync(input, null, ArticleStatus.Draft, null, null, ct);
        if (normalized.IsFailure(out var error, out var document))
            return DetailResult.Fail(error);
        var now = time.GetUtcNow();
        var record = ToRecord(Guid.NewGuid(), document, 1, now, now);
        var inserted = await repository.InsertArticleAsync(record, Summary(input.ChangeSummary, "Created"), ct);
        return inserted.IsFailure(out error, out _) ? DetailResult.Fail(error) : DetailResult.Ok(Detail(record));
    }

    public async Task<DetailResult> UpdateAsync(Guid id, ArticleInput input, CancellationToken ct)
    {
        if (input.ExpectedRevision is not { } expected)
            return DetailResult.Fail(BlogErrors.Invalid("Send the revision you edited (expectedRevision)."));
        if (await repository.FindArticleAsync(id, ct) is not { } record)
            return DetailResult.Fail(BlogErrors.NotFound("Story"));
        var current = BlogJson.Read<ArticleDocument>(record.Json);
        var normalized = await NormalizeAsync(input, id, current.Status, current.PublishAt, current.PublishedAt, ct);
        if (normalized.IsFailure(out var error, out var document))
            return DetailResult.Fail(error);
        if (document.Status is ArticleStatus.Published or ArticleStatus.Scheduled
            && EnsurePublishable(document) is Result.Failure refused)
            return DetailResult.Fail(refused.Error);
        var summary = Summary(
            input.ChangeSummary,
            current.Status == ArticleStatus.Published ? "Edited live story" : "Edited");
        var saved = await repository.UpdateArticleAsync(
            ToRecord(id, document, expected + 1, record.CreatedAt, time.GetUtcNow()),
            expected,
            summary,
            ct);
        return saved.Match(DetailOk, DetailResult.Fail);
    }

    public Task<DetailResult> PublishAsync(Guid id, int expectedRevision, CancellationToken ct)
    {
        return TransitionAsync(id, expectedRevision, d =>
        {
            if (EnsurePublishable(d) is Result.Failure refused)
                return Change.Fail(refused.Error);
            var now = time.GetUtcNow();
            var next = d with
            {
                Status = ArticleStatus.Published,
                PublishAt = null,
                PublishedAt = d.PublishedAt ?? now
            };
            return Change.Ok((next, "Published"));
        }, ct);
    }

    public Task<DetailResult> ScheduleAsync(
        Guid id,
        int expectedRevision,
        DateTimeOffset publishAt,
        CancellationToken ct)
    {
        return TransitionAsync(id, expectedRevision, d =>
        {
            if (d.Status == ArticleStatus.Published)
                return Change.Fail(BlogErrors.Invalid("The story is live. Return it to draft before scheduling it."));
            if (publishAt <= time.GetUtcNow().AddMinutes(1))
                return Change.Fail(BlogErrors.Invalid("Choose a publication time at least a minute from now."));
            if (EnsurePublishable(d) is Result.Failure refused)
                return Change.Fail(refused.Error);
            var at = publishAt.ToUniversalTime();
            var next = d with { Status = ArticleStatus.Scheduled, PublishAt = at };
            return Change.Ok((next, $"Scheduled for {at:yyyy-MM-dd HH:mm} UTC"));
        }, ct);
    }

    public Task<DetailResult> UnpublishAsync(Guid id, int expectedRevision, CancellationToken ct)
    {
        return TransitionAsync(
            id,
            expectedRevision,
            d => Change.Ok((d with { Status = ArticleStatus.Draft, PublishAt = null }, "Returned to draft")),
            ct);
    }

    public Task<DetailResult> ArchiveAsync(Guid id, int expectedRevision, CancellationToken ct)
    {
        return TransitionAsync(
            id,
            expectedRevision,
            d => Change.Ok((d with { Status = ArticleStatus.Archived, PublishAt = null }, "Archived")),
            ct);
    }

    /// <summary>Publishes every scheduled story whose time has come; returns the slugs published.</summary>
    /// <remarks>A story that cannot go live stays scheduled for the next pass and holds back no other.</remarks>
    public async Task<IReadOnlyList<string>> PublishDueAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var published = new List<string>();
        var left = new List<Guid>();
        while (true)
        {
            var due = await repository.GetDueArticlesAsync(now, left, DueBatchSize, ct);
            foreach (var record in due)
            {
                if (await PublishDueAsync(record, now, ct) is { } slug) published.Add(slug);
                else left.Add(record.Id);
            }

            if (due.Count < DueBatchSize) return published;
        }
    }

    public async Task<Result<IReadOnlyList<RevisionSummary>>> RevisionsAsync(Guid id, CancellationToken ct)
    {
        var revisions = await repository.GetRevisionSummariesAsync(id, ct);
        return revisions.Count == 0 && await repository.FindArticleAsync(id, ct) is null
            ? Result<IReadOnlyList<RevisionSummary>>.Fail(BlogErrors.NotFound("Story"))
            : Result<IReadOnlyList<RevisionSummary>>.Ok(revisions);
    }

    public async Task<DetailResult> RestoreAsync(
        Guid id,
        int revision,
        int expectedRevision,
        CancellationToken ct)
    {
        if (await repository.FindArticleAsync(id, ct) is not { } record)
            return DetailResult.Fail(BlogErrors.NotFound("Story"));
        if (await repository.FindRevisionAsync(id, revision, ct) is not { } snapshot)
            return DetailResult.Fail(BlogErrors.NotFound("Revision"));
        var current = BlogJson.Read<ArticleDocument>(record.Json);
        var restored = BlogJson.Read<ArticleDocument>(snapshot.Json) with
        {
            // Restoring content never silently changes what is live, nor which stories are one in other languages.
            Status = current.Status,
            PublishAt = current.PublishAt,
            PublishedAt = current.PublishedAt,
            TranslationKey = current.TranslationKey,
        };
        if (await IsSlugTakenAsync(restored.Slug, id, ct))
            return DetailResult.Fail(BlogErrors.Conflict($"Another story now uses '{restored.Slug}'."));
        if (!HasPublicPage(restored.Publication, restored.Language))
            return DetailResult.Fail(BlogErrors.Invalid(EnglishOnly));
        if (!await repository.HasTopicAsync(restored.Topic, ct))
            return DetailResult.Fail(UnknownTopic(restored.Topic));
        var checkedLinks = await LinksAsync(
            id,
            restored.Slug,
            restored.RelatedSlugs,
            restored.TextileSlugs,
            restored.Cover?.MediaSha256,
            ct);
        if (checkedLinks.IsFailure(out var error, out var links))
            return DetailResult.Fail(error);
        restored = restored with { RelatedSlugs = links.Related, TextileSlugs = links.Textiles };
        if (restored.Status is ArticleStatus.Published or ArticleStatus.Scheduled
            && EnsurePublishable(restored) is Result.Failure refused)
            return DetailResult.Fail(refused.Error);
        var saved = await repository.UpdateArticleAsync(
            ToRecord(id, restored, expectedRevision + 1, record.CreatedAt, time.GetUtcNow()),
            expectedRevision,
            $"Restored revision {revision}",
            ct);
        return saved.Match(DetailOk, DetailResult.Fail);
    }

    /// <summary>
    /// Creates a draft edition in another language: same structure, sources, cover and pieces, linked by translation
    /// key; the text is copied for translating in place. Related stories are cleared (they belong to the source
    /// language). </summary>
    public async Task<DetailResult> TranslateAsync(Guid id, string language, CancellationToken ct)
    {
        if (language is not ("en" or "uz" or "ru"))
            return DetailResult.Fail(BlogErrors.Invalid("Language must be en, uz or ru."));
        if (await repository.FindArticleAsync(id, ct) is not { } record)
            return DetailResult.Fail(BlogErrors.NotFound("Story"));
        var source = BlogJson.Read<ArticleDocument>(record.Json);
        if (source.Language == language)
            return DetailResult.Fail(BlogErrors.Invalid("The story is already in that language."));
        if (!HasPublicPage(source.Publication, language))
            return DetailResult.Fail(BlogErrors.Invalid(EnglishOnly));
        if (!await repository.HasTopicAsync(source.Topic, ct))
            return DetailResult.Fail(UnknownTopic(source.Topic));
        var key = source.TranslationKey ?? await GroupKeyAsync(source.Slug, ct);
        if (await repository.HasEditionAsync(key, language, ct))
            return DetailResult.Fail(BlogErrors.Conflict("An edition in that language already exists."));
        var now = time.GetUtcNow();
        var linked = source.TranslationKey is null
            ? new ArticleUpdateModel(
                ToRecord(id, source with { TranslationKey = key }, record.Revision + 1, record.CreatedAt, now),
                record.Revision,
                $"Linked translation group '{key}'")
            : null;
        var edition = source with
        {
            Slug = await EditionSlugAsync(source.Slug, language, ct),
            Language = language,
            Status = ArticleStatus.Draft,
            PublishAt = null,
            PublishedAt = null,
            RelatedSlugs = [],
            TranslationKey = key,
        };
        var inserted = await repository.InsertEditionAsync(
            ToRecord(Guid.NewGuid(), edition, 1, now, now),
            $"Translation draft ({source.Language} → {language})",
            linked,
            ct);
        return inserted.Match(DetailOk, DetailResult.Fail);
    }

    /// <summary>Tells why a story cannot go live, as one message; succeeds when it is publishable.</summary>
    public static Result EnsurePublishable(ArticleDocument d)
    {
        if (!HasPublicPage(d.Publication, d.Language)) return Result.Fail(BlogErrors.Invalid(EnglishOnly));
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(d.Excerpt)) missing.Add("excerpt");
        if (string.IsNullOrWhiteSpace(d.Intro)) missing.Add("introduction");
        if (d.Sections.Count == 0 || d.Sections.Any(s => string.IsNullOrWhiteSpace(ArticleFormatting.Text(s))))
            missing.Add("at least one section with a paragraph");
        if (d.Cover is { } cover && (string.IsNullOrWhiteSpace(cover.Alt) || string.IsNullOrWhiteSpace(cover.Caption)))
            missing.Add("cover description and caption");
        if (d.Publication == "atlas")
        {
            if (d.Sources.Count == 0) missing.Add("a supporting source");
            if (d.Kind is "textile" or "archive")
            {
                if (d.Cover is null) missing.Add("an identified object image");
                if (!HasObjectIdentity(d.Textile))
                    missing.Add(
                        "object identity, collection, place, period, materials and technique (mark unknown "
                            + "explicitly)");
            }
            if (d.Cover is not null && d.ImageProvenance is null) missing.Add("image credit, rights and source");
        }
        if (d.Publication == "wear" && d.Occasions.Count == 0) missing.Add("an occasion");
        return missing.Count > 0
            ? Result.Fail(BlogErrors.Invalid($"Before publishing, add: {string.Join(", ", missing)}."))
            : Result.Ok();
    }

    public static int Words(ArticleDocument d)
    {
        return new[] { d.Intro ?? "", d.Takeaway ?? "", d.ClosingQuestion ?? "" }
            .Concat(d.Sections.SelectMany(s => new[] { ArticleFormatting.Text(s) }.Concat(s.List ?? [])))
            .Sum(text => text.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Length);
    }

    public static int ReadMinutes(int words)
    {
        return Math.Max(1, (int)Math.Ceiling(words / 200.0));
    }

    /// <summary>Tells whether a publication has pages in a language: Atlas and Wear route English only.</summary>
    private static bool HasPublicPage(string publication, string language)
    {
        return publication == "blog" || language == "en";
    }

    private static bool HasObjectIdentity(TextileDetails? textile)
    {
        return textile is not null
            && !string.IsNullOrWhiteSpace(textile.ObjectId)
            && !string.IsNullOrWhiteSpace(textile.Collection)
            && !string.IsNullOrWhiteSpace(textile.Place)
            && !string.IsNullOrWhiteSpace(textile.Period)
            && !string.IsNullOrWhiteSpace(textile.Materials)
            && !string.IsNullOrWhiteSpace(textile.Technique);
    }

    private async Task<DetailResult> TransitionAsync(
        Guid id,
        int expectedRevision,
        Func<ArticleDocument, Result<(ArticleDocument Next, string Summary)>> change,
        CancellationToken ct)
    {
        if (await repository.FindArticleAsync(id, ct) is not { } record)
            return DetailResult.Fail(BlogErrors.NotFound("Story"));
        if (record.Revision != expectedRevision)
            return DetailResult.Fail(
                BlogErrors.Conflict($"The story changed (now revision {record.Revision}). Reload first."));
        var current = BlogJson.Read<ArticleDocument>(record.Json);
        if (change(current).IsFailure(out var error, out var changed))
            return DetailResult.Fail(error);
        // Archived stories do not hold their topic, so it may be gone when one comes back.
        if (current.Status == ArticleStatus.Archived
            && changed.Next.Status != ArticleStatus.Archived
            && !await repository.HasTopicAsync(current.Topic, ct))
            return DetailResult.Fail(
                BlogErrors.Invalid($"The topic '{current.Topic}' was deleted. Choose another topic first."));
        var saved = await repository.UpdateArticleAsync(
            ToRecord(id, changed.Next, expectedRevision + 1, record.CreatedAt, time.GetUtcNow()),
            expectedRevision,
            changed.Summary,
            ct);
        return saved.Match(DetailOk, DetailResult.Fail);
    }

    /// <summary>Publishes one due story; returns its slug, or none when it stays scheduled.</summary>
    private async Task<string?> PublishDueAsync(ArticleRecord record, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            var document = BlogJson.Read<ArticleDocument>(record.Json);
            if (EnsurePublishable(document) is Result.Failure refused)
            {
                LogDueArticleRefused(record.Id, refused.Error.Type);
                return null;
            }

            var next = document with
            {
                Status = ArticleStatus.Published,
                PublishAt = null,
                PublishedAt = document.PublishedAt ?? document.PublishAt ?? now,
            };
            var saved = await repository.UpdateArticleAsync(
                ToRecord(record.Id, next, record.Revision + 1, record.CreatedAt, now),
                record.Revision,
                "Published on schedule",
                ct);
            if (!saved.IsFailure(out var error, out _)) return document.Slug;
            // An editor saved the story meanwhile; the next pass reads the revision they left.
            if (error.Type != AppErrorType.Conflict) LogDueArticleRefused(record.Id, error.Type);
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogDueArticleFailed(exception, record.Id);
            return null;
        }
    }

    private async Task<DocumentResult> NormalizeAsync(
        ArticleInput input,
        Guid? id,
        string status,
        DateTimeOffset? publishAt,
        DateTimeOffset? publishedAt,
        CancellationToken ct)
    {
        // Before any query: PostgreSQL takes no NUL, even to look an address up.
        if (input.Texts().FindRefusal() is { } unreadable) return DocumentResult.Fail(unreadable);
        if (!Publications.All.Contains(input.Publication))
            return Invalid("Publication must be blog, atlas or wear.");
        if (!Publications.Kinds.Contains(input.Kind))
            return Invalid("Unknown editorial content kind.");
        if (input.Kind is "textile" or "archive" && input.Publication != "atlas")
            return Invalid("Object records belong to Atlas.");
        if (input.Publication == "wear" && input.Kind != "guide")
            return Invalid("Wear content must be a guide.");
        var slug = input.Slug.Trim();
        if (!Slug().IsMatch(slug) || slug.Length > KeyBounds.SlugMaxLength)
            return Invalid(
                $"The address must be lowercase words joined by single hyphens (max {KeyBounds.SlugMaxLength}).");
        if (await IsSlugTakenAsync(slug, id, ct))
            return DocumentResult.Fail(BlogErrors.Conflict($"Another story already uses the address '{slug}'."));
        if (!await repository.HasTopicAsync(input.Topic, ct))
            return DocumentResult.Fail(UnknownTopic(input.Topic));
        if (input.Language is not ("en" or "uz" or "ru"))
            return Invalid("Language must be en, uz or ru.");
        if (!HasPublicPage(input.Publication, input.Language))
            return Invalid(EnglishOnly);

        var sources = new List<ArticleSource>();
        foreach (var s in input.Sources)
        {
            if (TooLong(s.Label, ArticleSectionBounds.SourceLabelMaxLength, out var label, out var error))
                return DocumentResult.Fail(error);
            if (label is null) return Invalid("Every source needs a label.");
            if (!Uri.TryCreate(s.Url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                return Invalid($"Source '{label}' needs an https:// address.");
            if (TooLong(s.Supports, ArticleSectionBounds.SourceSupportsMaxLength, out var supports, out error))
                return DocumentResult.Fail(error);
            sources.Add(new ArticleSource(label, uri.ToString(), supports));
        }

        var sections = new List<ArticleSection>();
        foreach (var s in input.Sections)
        {
            var section = Section(s, sources.Count);
            if (section.IsFailure(out var error, out var normalized)) return DocumentResult.Fail(error);
            sections.Add(normalized);
        }

        var checkedLinks = await LinksAsync(
            id,
            slug,
            input.RelatedSlugs,
            input.TextileSlugs,
            input.Cover?.MediaSha256,
            ct);
        if (checkedLinks.IsFailure(out var refused, out var links)) return DocumentResult.Fail(refused);

        ArticleCover? cover = null;
        if (input.Cover is { } c)
        {
            if (TooLong(c.Alt, ArticleImageBounds.AltMaxLength, out var alt, out var error)
                || TooLong(c.Caption, ArticleImageBounds.CaptionMaxLength, out var caption, out error)
                || TooLong(c.CardClass, ArticleImageBounds.CardClassMaxLength, out var cardClass, out error))
                return DocumentResult.Fail(error);
            cover = new ArticleCover(c.MediaSha256, alt ?? "", caption ?? "", cardClass);
        }

        ImageProvenance? provenance = null;
        if (input.ImageProvenance is { } evidence)
        {
            var provenanceResult = Provenance(evidence);
            if (provenanceResult.IsFailure(out var error, out var checkedProvenance))
                return DocumentResult.Fail(error);
            provenance = checkedProvenance;
        }

        TextileDetails? textile = null;
        if (input.Textile is { } t)
        {
            var textileResult = Textile(t);
            if (textileResult.IsFailure(out var error, out var checkedTextile)) return DocumentResult.Fail(error);
            textile = checkedTextile;
        }

        return Document(
            input,
            slug,
            status,
            publishAt,
            publishedAt,
            sections,
            sources,
            links.Related,
            cover,
            provenance,
            textile,
            links.Textiles);
    }

    /// <summary>Checks the stories and the cover a story names; returns its links by their current addresses.</summary>
    /// <param name="id">The story's id; none while it is new.</param>
    /// <param name="address">The story's own address, which it never links.</param>
    /// <param name="related">The related stories' addresses.</param>
    /// <param name="textiles">The linked Atlas objects' addresses.</param>
    /// <param name="coverSha256">The cover's SHA-256; none without a cover.</param>
    /// <param name="ct">The cancellation token.</param>
    private async Task<LinksResult> LinksAsync(
        Guid? id,
        string address,
        IReadOnlyList<string> related,
        IReadOnlyList<string> textiles,
        string? coverSha256,
        CancellationToken ct)
    {
        var relatedSlugs = DistinctValues(related).Where(slug => slug != address).ToList();
        var textileSlugs = DistinctValues(textiles).Where(slug => slug != address).ToList();
        var stories = await repository.GetArticlesBySlugAsync(relatedSlugs.Concat(textileSlugs).ToList(), ct);

        if (relatedSlugs.Find(slug => !stories.ContainsKey(slug)) is { } unknown)
            return LinksResult.Fail(BlogErrors.Invalid($"Related story '{unknown}' does not exist."));
        var relatedStories = Others(relatedSlugs);
        if (relatedStories.Count > ArticleBounds.RelatedMaxCount)
            return LinksResult.Fail(
                BlogErrors.Invalid($"Choose up to {ArticleBounds.RelatedMaxCount} related stories."));

        if (coverSha256 is not null && await repository.FindMediaAsync(coverSha256, ct) is null)
            return LinksResult.Fail(BlogErrors.Invalid("Upload the cover image before using it."));

        foreach (var slug in textileSlugs)
        {
            if (!stories.TryGetValue(slug, out var record))
                return LinksResult.Fail(BlogErrors.Invalid($"Linked textile '{slug}' does not exist."));
            if (record.Id == id) continue;
            var document = BlogJson.Read<ArticleDocument>(record.Json);
            if (document.Publication != "atlas" || document.Kind is not ("textile" or "archive"))
                return LinksResult.Fail(BlogErrors.Invalid($"'{slug}' is not an Atlas object."));
        }

        var textileStories = Others(textileSlugs);
        if (textileStories.Count > ArticleBounds.TextileLinkMaxCount)
            return LinksResult.Fail(
                BlogErrors.Invalid($"Link up to {ArticleBounds.TextileLinkMaxCount} Atlas objects."));
        return LinksResult.Ok((relatedStories, textileStories));

        // The current addresses of the stories named, without this one under a former address of its own.
        List<string> Others(IEnumerable<string> slugs)
        {
            return slugs
                .Select(slug => stories[slug])
                .Where(story => story.Id != id)
                .Select(story => story.Slug)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }
    }

    /// <summary>Reads the document's own text fields in the order they are stored, and assembles it.</summary>
    private static DocumentResult Document(
        ArticleInput input,
        string slug,
        string status,
        DateTimeOffset? publishAt,
        DateTimeOffset? publishedAt,
        IReadOnlyList<ArticleSection> sections,
        IReadOnlyList<ArticleSource> sources,
        IReadOnlyList<string> related,
        ArticleCover? cover,
        ImageProvenance? provenance,
        TextileDetails? textile,
        IReadOnlyList<string> textiles)
    {
        if (Tags(input.Places).IsFailure(out var error, out var places)
            || Tags(input.Techniques).IsFailure(out error, out var techniques)
            || Tags(input.Motifs).IsFailure(out error, out var motifs)
            || Tags(input.Occasions).IsFailure(out error, out var occasions))
            return DocumentResult.Fail(error);
        if (TooLong(input.Title, ArticleBounds.TitleMaxLength, out var title, out error))
            return DocumentResult.Fail(error);
        if (title is null) return Invalid("A story needs a title.");
        if (TooLong(input.Excerpt, ArticleBounds.ExcerptMaxLength, out var excerpt, out error)
            || TooLong(input.Intro, ArticleBounds.IntroMaxLength, out var intro, out error)
            || TooLong(input.Format, ArticleBounds.FormatMaxLength, out var format, out error)
            || TooLong(input.ReaderPromise, ArticleBounds.ReaderPromiseMaxLength, out var readerPromise, out error)
            || TooLong(input.Takeaway, ArticleBounds.TakeawayMaxLength, out var takeaway, out error)
            || TooLong(
                input.ClosingQuestion,
                ArticleBounds.ClosingQuestionMaxLength,
                out var closingQuestion,
                out error)
            || TooLong(input.CardPrompt, ArticleBounds.CardPromptMaxLength, out var cardPrompt, out error)
            || TooLong(input.SeoTitle, ArticleBounds.SeoTitleMaxLength, out var seoTitle, out error)
            || TooLong(
                input.SeoDescription,
                ArticleBounds.SeoDescriptionMaxLength,
                out var seoDescription,
                out error)
            || TooLong(input.TranslationKey, KeyBounds.TranslationKeyMaxLength, out var translationKey, out error)
            || Products(input.ProductIds).IsFailure(out error, out var products))
            return DocumentResult.Fail(error);

        return DocumentResult.Ok(new ArticleDocument
        {
            Publication = input.Publication,
            Kind = input.Kind,
            Places = places,
            Techniques = techniques,
            Motifs = motifs,
            Occasions = occasions,
            TextileSlugs = textiles,
            Textile = textile,
            ImageProvenance = provenance,
            Slug = slug,
            Topic = input.Topic,
            Status = status,
            Language = input.Language,
            Title = title,
            Excerpt = excerpt,
            Intro = intro,
            Format = format,
            ReaderPromise = readerPromise,
            Sections = sections,
            Takeaway = takeaway,
            ClosingQuestion = closingQuestion,
            Sources = sources,
            RelatedSlugs = related,
            CardPrompt = cardPrompt,
            Cover = cover,
            ProductIds = products,
            PublishAt = publishAt,
            PublishedAt = publishedAt,
            SeoTitle = seoTitle,
            SeoDescription = seoDescription,
            TranslationKey = translationKey,
        });
    }

    /// <summary>Checks one section: its heading, paragraphs in their format, list items and cited sources.</summary>
    private static Result<ArticleSection> Section(ArticleSection s, int sourceCount)
    {
        if (TooLong(s.Heading, ArticleSectionBounds.HeadingMaxLength, out var heading, out var error))
            return Result<ArticleSection>.Fail(error);
        if (heading is null) return Result<ArticleSection>.Fail(BlogErrors.Invalid("Every section needs a heading."));
        var paragraphs = new List<string>();
        foreach (var p in s.Paragraphs ?? [])
        {
            if (s.Format == "markdown")
            {
                if (!string.IsNullOrWhiteSpace(p)) paragraphs.Add(p.Replace("\r\n", "\n"));
                continue;
            }
            if (TooLong(p, ArticleSectionBounds.ParagraphMaxLength, out var paragraph, out error))
                return Result<ArticleSection>.Fail(error);
            if (paragraph is not null) paragraphs.Add(paragraph);
        }
        if (ArticleFormatting.Validate(s.Format, paragraphs) is Result.Failure refused)
            return Result<ArticleSection>.Fail(refused.Error);
        var list = new List<string>();
        foreach (var item in s.List ?? [])
        {
            if (TooLong(item, ArticleSectionBounds.ListItemMaxLength, out var text, out error))
                return Result<ArticleSection>.Fail(error);
            if (text is not null) list.Add(text);
        }
        var indexes = (s.SourceIndexes ?? []).Distinct().ToList();
        if (indexes.Any(i => i < 0 || i >= sourceCount))
            return Result<ArticleSection>.Fail(BlogErrors.Invalid($"Section '{heading}' cites a missing source."));
        return Result<ArticleSection>.Ok(new ArticleSection(
            heading,
            paragraphs,
            list.Count == 0 ? null : list,
            indexes.Count == 0 ? null : indexes,
            s.Format));
    }

    /// <summary>Checks an image's provenance: its kind, an HTTPS source, its credit and its rights statement.</summary>
    private static Result<ImageProvenance> Provenance(ImageProvenance evidence)
    {
        if (evidence.Kind is not ("archival" or "photograph" or "creative-visualization"))
            return Result<ImageProvenance>.Fail(
                BlogErrors.Invalid("Choose image provenance: archival, photograph or creative-visualization."));
        if (!Uri.TryCreate(evidence.SourceUrl, UriKind.Absolute, out var sourceUri) || sourceUri.Scheme != "https")
            return Result<ImageProvenance>.Fail(BlogErrors.Invalid("Image provenance needs an https source URL."));
        if (TooLong(evidence.Credit, ArticleImageBounds.CreditMaxLength, out var credit, out var error))
            return Result<ImageProvenance>.Fail(error);
        if (credit is null) return Result<ImageProvenance>.Fail(BlogErrors.Invalid("Add the image credit."));
        if (TooLong(evidence.Rights, ArticleImageBounds.RightsMaxLength, out var rights, out error))
            return Result<ImageProvenance>.Fail(error);
        if (rights is null)
            return Result<ImageProvenance>.Fail(BlogErrors.Invalid("Add the actual image rights statement."));
        return Result<ImageProvenance>.Ok(evidence with
        {
            Credit = credit,
            Rights = rights,
            SourceUrl = sourceUri.ToString(),
        });
    }

    /// <summary>Checks an object record's fields against their lengths, in the order they are stored.</summary>
    private static Result<TextileDetails> Textile(TextileDetails t)
    {
        if (TooLong(t.ObjectId, TextileBounds.ObjectIdMaxLength, out var objectId, out var error)
            || TooLong(t.Collection, TextileBounds.CollectionMaxLength, out var collection, out error)
            || TooLong(t.Place, TextileBounds.PlaceMaxLength, out var place, out error)
            || TooLong(t.Period, TextileBounds.PeriodMaxLength, out var period, out error)
            || TooLong(t.Materials, TextileBounds.MaterialsMaxLength, out var materials, out error)
            || TooLong(t.Technique, TextileBounds.TechniqueMaxLength, out var technique, out error)
            || TooLong(t.Dimensions, TextileBounds.DimensionsMaxLength, out var dimensions, out error)
            || TooLong(t.Maker, TextileBounds.MakerMaxLength, out var maker, out error)
            || TooLong(t.AttributionNote, TextileBounds.AttributionNoteMaxLength, out var attributionNote, out error))
            return Result<TextileDetails>.Fail(error);
        return Result<TextileDetails>.Ok(new TextileDetails(
            objectId ?? "",
            collection ?? "",
            place ?? "",
            period ?? "",
            materials ?? "",
            technique ?? "",
            dimensions,
            maker,
            attributionNote));
    }

    private async Task<bool> IsSlugTakenAsync(string slug, Guid? id, CancellationToken ct)
    {
        return await repository.FindArticleBySlugAsync(slug, ct) is { } existing && existing.Id != id;
    }

    /// <summary>Returns a free address for an edition: the source's, cut so the language and a number fit.</summary>
    private async Task<string> EditionSlugAsync(string source, string language, CancellationToken ct)
    {
        for (var n = 1; ; n++)
        {
            var suffix = n == 1 ? $"-{language}" : $"-{language}-{n}";
            var room = Math.Min(source.Length, KeyBounds.SlugMaxLength - suffix.Length);
            var slug = source[..room].TrimEnd('-') + suffix;
            if ((await repository.GetArticlesBySlugAsync([slug], ct)).Count == 0) return slug;
        }
    }

    /// <summary>Returns a free key for a story's new group: its address, with a number while that is held.</summary>
    private async Task<string> GroupKeyAsync(string slug, CancellationToken ct)
    {
        for (var n = 1; ; n++)
        {
            var suffix = n == 1 ? "" : $"-{n}";
            var room = Math.Min(slug.Length, KeyBounds.TranslationKeyMaxLength - suffix.Length);
            var key = slug[..room].TrimEnd('-') + suffix;
            if (!await repository.HasTranslationGroupAsync(key, ct)) return key;
        }
    }

    public static ArticleRecord ToRecord(
        Guid id,
        ArticleDocument d,
        int revision,
        DateTimeOffset created,
        DateTimeOffset updated)
    {
        return new()
        {
            Id = id,
            Slug = d.Slug,
            Topic = d.Topic,
            Status = d.Status,
            PublishAt = d.PublishAt,
            PublishedAt = d.PublishedAt,
            Revision = revision,
            CreatedAt = created,
            UpdatedAt = updated,
            Json = BlogJson.Write(d),
        };
    }

    private static ArticleSummary Summarize(ArticleRecord record, ArticleDocument document)
    {
        var words = Words(document);
        return new ArticleSummary(
            record.Id,
            document.Slug,
            document.Topic,
            document.Status,
            document.Title,
            document.Excerpt,
            ReadMinutes(words),
            words,
            document.Cover is not null,
            document.ProductIds.Count,
            document.PublishAt,
            document.PublishedAt,
            record.Revision,
            record.UpdatedAt,
            document.Language,
            document.TranslationKey,
            document.Publication,
            document.Kind,
            ScheduleRefusal(document));
    }

    private static ArticleDetail Detail(ArticleRecord r)
    {
        var document = BlogJson.Read<ArticleDocument>(r.Json);
        var words = Words(document);
        return new ArticleDetail(
            r.Id,
            document,
            r.Revision,
            r.CreatedAt,
            r.UpdatedAt,
            ReadMinutes(words),
            words,
            ScheduleRefusal(document));
    }

    /// <summary>Tells why the scheduled pass leaves a scheduled story as it is; none for any other story.</summary>
    private static string? ScheduleRefusal(ArticleDocument d)
    {
        return d.Status == ArticleStatus.Scheduled && EnsurePublishable(d) is Result.Failure refused
            ? refused.Error.Message
            : null;
    }

    private static DetailResult DetailOk(ArticleRecord record)
    {
        return DetailResult.Ok(Detail(record));
    }

    private static DocumentResult Invalid(string message)
    {
        return DocumentResult.Fail(BlogErrors.Invalid(message));
    }

    private static AppError UnknownTopic(string topic)
    {
        return BlogErrors.Invalid($"Unknown topic '{topic}'.");
    }

    /// <summary>Trims <paramref name="value"/> into <paramref name="text"/>, none when blank; tells whether it is
    /// longer than <paramref name="max"/>, with the refusal in <paramref name="error"/>.</summary>
    private static bool TooLong(string? value, int max, out string? text, [NotNullWhen(true)] out AppError? error)
    {
        var trimmed = value?.Trim();
        text = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        error = text?.Length > max ? BlogErrors.Invalid($"Text is longer than {max} characters.") : null;
        return error is not null;
    }

    /// <summary>Returns the trimmed, distinct values that are not blank.</summary>
    private static List<string> DistinctValues(IReadOnlyList<string> values)
    {
        return values
            .Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Reads the story's distinct catalogue pieces; refuses an overlong id or too many pieces.</summary>
    private static TagsResult Products(IReadOnlyList<string> values)
    {
        var ids = DistinctValues(values);
        if (ids.Exists(id => id.Length > ArticleBounds.ProductIdMaxLength))
            return TagsResult.Fail(
                BlogErrors.Invalid($"A piece id is longer than {ArticleBounds.ProductIdMaxLength} characters."));
        return ids.Count > ArticleBounds.ProductMaxCount
            ? TagsResult.Fail(BlogErrors.Invalid($"Choose up to {ArticleBounds.ProductMaxCount} pieces."))
            : TagsResult.Ok(ids);
    }

    /// <summary>Reads one axis's distinct tags, ignoring case; refuses an overlong tag or too many tags.</summary>
    private static TagsResult Tags(IReadOnlyList<string>? values)
    {
        var tags = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in values ?? [])
        {
            if (TooLong(value, ArticleBounds.TagMaxLength, out var tag, out var error)) return TagsResult.Fail(error);
            if (tag is not null && seen.Add(tag)) tags.Add(tag);
        }

        return tags.Count > ArticleBounds.TagMaxCount
            ? TagsResult.Fail(BlogErrors.Invalid($"Use up to {ArticleBounds.TagMaxCount} tags of one kind."))
            : TagsResult.Ok(tags);
    }

    private static string Summary(string? requested, string fallback)
    {
        return string.IsNullOrWhiteSpace(requested)
            ? fallback
            : requested.Trim()[..Math.Min(ArticleBounds.ChangeSummaryMaxLength, requested.Trim().Length)];
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex Slug();

    [LoggerMessage(EventId = 2401, Level = LogLevel.Warning,
        Message = "Scheduled story {ArticleId} cannot go live ({ErrorType}); it stays scheduled for the next pass")]
    private partial void LogDueArticleRefused(Guid articleId, AppErrorType errorType);

    [LoggerMessage(EventId = 2402, Level = LogLevel.Warning,
        Message = "Scheduled story {ArticleId} failed to publish; the next pass tries it again")]
    private partial void LogDueArticleFailed(Exception exception, Guid articleId);

    /// <summary>Builds the outcome of a lifecycle change: the next document and its history summary.</summary>
    private static class Change
    {
        public static Result<(ArticleDocument Next, string Summary)> Ok((ArticleDocument Next, string Summary) change)
        {
            return Result<(ArticleDocument Next, string Summary)>.Ok(change);
        }

        public static Result<(ArticleDocument Next, string Summary)> Fail(AppError error)
        {
            return Result<(ArticleDocument Next, string Summary)>.Fail(error);
        }
    }
}
