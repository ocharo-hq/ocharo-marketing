using Microsoft.EntityFrameworkCore;
using OcharoBlog.Application.Blog;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Persistence.Blog.Errors;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoBlog.Persistence.Blog;

/// <summary>PostgreSQL-backed blog state with revision checks enforced inside one transaction.</summary>
public sealed class BlogRepository(OcharoBlogDbContext db) : IBlogRepository
{
    /// <summary>Reads stories by address and holds those: waits for a rename, and makes a later one wait.</summary>
    private const string HoldBySlug =
        $"SELECT * FROM {BlogSchema.Name}.articles WHERE slug = ANY({{0}}) ORDER BY id FOR KEY SHARE";

    /// <summary>Reads stories by id and holds their addresses, as <see cref="HoldBySlug"/> does.</summary>
    private const string HoldById =
        $"SELECT * FROM {BlogSchema.Name}.articles WHERE id = ANY({{0}}) ORDER BY id FOR KEY SHARE";

    /// <summary>Takes a story before its rename, once every save that links its address has committed.</summary>
    private const string TakeForRename = $"SELECT 1 FROM {BlogSchema.Name}.articles WHERE id = {{0}} FOR UPDATE";

    /// <summary>Runs the function <c>003-story-integrity</c> made for the renames of an earlier release.</summary>
    private const string AdoptEarlierRenames = $"SELECT {BlogSchema.Name}.adopt_earlier_renames() AS \"Value\"";

    public async Task<IReadOnlyList<ArticleRecord>> GetArticlesAsync(CancellationToken ct) =>
        await db.Articles.AsNoTracking().ToListAsync(ct);

    public async Task<IReadOnlyList<ArticleRecord>> GetPublishedArticlesAsync(
        string? publication,
        string? language,
        CancellationToken ct)
    {
        var published = db.Articles.AsNoTracking().Where(a => a.Status == ArticleStatus.Published);
        if (publication is not null)
            published = published.Where(a => EF.Property<string?>(a, ArticleColumns.Publication) == publication);
        if (language is not null)
            published = published.Where(a => EF.Property<string?>(a, ArticleColumns.Language) == language);
        return await published.OrderByDescending(a => a.PublishedAt).ThenBy(a => a.Slug).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ArticleRecord>> GetDueArticlesAsync(
        DateTimeOffset now,
        IReadOnlyCollection<Guid> skipped,
        int limit,
        CancellationToken ct)
    {
        var due = db.Articles.AsNoTracking().Where(a => a.Status == ArticleStatus.Scheduled && a.PublishAt <= now);
        if (skipped.Count > 0)
        {
            var ids = skipped.ToList();
            due = due.Where(a => !ids.Contains(a.Id));
        }

        return await due.OrderBy(a => a.PublishAt).ThenBy(a => a.Id).Take(limit).ToListAsync(ct);
    }

    public Task<ArticleRecord?> FindArticleAsync(Guid id, CancellationToken ct) =>
        db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<ArticleRecord?> FindArticleBySlugAsync(string slug, CancellationToken ct) =>
        db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.Slug == slug, ct);

    public async Task<IReadOnlyDictionary<string, ArticleRecord>> GetArticlesBySlugAsync(
        IReadOnlyCollection<string> slugs,
        CancellationToken ct)
    {
        var asked = slugs.Distinct(StringComparer.Ordinal).ToList();
        if (asked.Count == 0) return new Dictionary<string, ArticleRecord>();

        var found = await db.Articles.AsNoTracking()
            .Where(a => asked.Contains(a.Slug))
            .ToDictionaryAsync(a => a.Slug, StringComparer.Ordinal, ct);
        var missing = asked.Where(slug => !found.ContainsKey(slug)).ToList();
        if (missing.Count == 0) return found;

        var renamed = await db.ArticleSlugs.AsNoTracking()
            .Where(former => missing.Contains(former.Slug))
            .Join(
                db.Articles.AsNoTracking(),
                former => former.ArticleId,
                article => article.Id,
                (former, article) => new { former.Slug, Article = article })
            .ToListAsync(ct);
        foreach (var former in renamed) found[former.Slug] = former.Article;
        return found;
    }

    public Task<ArticleRecord?> FindPublishedArticleByFormerSlugAsync(string slug, CancellationToken ct) =>
        db.ArticleSlugs.AsNoTracking()
            .Where(former => former.Slug == slug)
            .Join(
                db.Articles.AsNoTracking().Where(article => article.Status == ArticleStatus.Published),
                former => former.ArticleId,
                article => article.Id,
                (former, article) => article)
            .FirstOrDefaultAsync(ct);

    public Task<bool> HasEditionAsync(string translationKey, string language, CancellationToken ct) =>
        db.Articles.AnyAsync(
            a => a.Status != ArticleStatus.Archived
                && EF.Property<string?>(a, ArticleColumns.Language) == language
                && (EF.Property<string?>(a, ArticleColumns.TranslationKey) == translationKey
                    || (EF.Property<string?>(a, ArticleColumns.TranslationKey) == null && a.Slug == translationKey)),
            ct);

    public Task<bool> HasTranslationGroupAsync(string translationKey, CancellationToken ct) =>
        db.Articles.AnyAsync(a => EF.Property<string?>(a, ArticleColumns.TranslationKey) == translationKey, ct);

    public Task<Result<ArticleRecord>> InsertArticleAsync(
        ArticleRecord record,
        string summary,
        CancellationToken ct)
    {
        return WriteAsync(async () =>
        {
            await MoveLinksAsync(record, ct);
            return await StageInsertAsync(record, summary, ct);
        }, ct);
    }

    public Task<Result<ArticleRecord>> InsertEditionAsync(
        ArticleRecord edition,
        string summary,
        ArticleUpdateModel? source,
        CancellationToken ct)
    {
        return WriteAsync(async () =>
        {
            if (source is not null && (await StageUpdateAsync(source, ct)).IsFailure(out var error, out _))
                return Result<ArticleRecord>.Fail(error);
            await MoveLinksAsync(edition, ct);
            return await StageInsertAsync(edition, summary, ct);
        }, ct);
    }

    public Task<Result<int>> InsertSeedAsync(BlogSeedModel seed, CancellationToken ct)
    {
        return WriteAsync(async () =>
        {
            foreach (var topic in seed.Topics)
            {
                if ((await StageTopicAsync(topic, 0, ct)).IsFailure(out var refused, out _))
                    return Result<int>.Fail(refused);
            }

            // The key behind a live story's topic is one EF does not map, so the topics go in first.
            await db.SaveChangesAsync(ct);
            foreach (var article in seed.Articles)
            {
                if ((await StageInsertAsync(article, seed.Summary, ct)).IsFailure(out var refused, out _))
                    return Result<int>.Fail(refused);
            }

            return (await StageSettingsAsync(seed.Settings, seed.ExpectedSettingsRevision, ct))
                .Map(_ => seed.Articles.Count);
        }, ct);
    }

    public Task<Result<ArticleRecord>> UpdateArticleAsync(
        ArticleRecord record,
        int expectedRevision,
        string summary,
        CancellationToken ct)
    {
        return WriteAsync(() => StageUpdateAsync(new ArticleUpdateModel(record, expectedRevision, summary), ct), ct);
    }

    public async Task<int> AdoptEarlierRenamesAsync(CancellationToken ct) =>
        (await db.Database.SqlQueryRaw<int>(AdoptEarlierRenames).ToListAsync(ct))[0];

    public async Task<IReadOnlyList<RevisionSummary>> GetRevisionSummariesAsync(Guid articleId, CancellationToken ct) =>
        await db.ArticleRevisions
            .Where(r => r.ArticleId == articleId)
            .OrderByDescending(r => r.Revision)
            .Select(r => new RevisionSummary(r.Revision, r.SavedAt, r.Summary))
            .ToListAsync(ct);

    public Task<ArticleRevisionRecord?> FindRevisionAsync(Guid articleId, int revision, CancellationToken ct) =>
        db.ArticleRevisions.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ArticleId == articleId && r.Revision == revision, ct);

    public async Task<IReadOnlyList<TopicRecord>> GetTopicsAsync(CancellationToken ct) =>
        await db.Topics.AsNoTracking().ToListAsync(ct);

    public Task<bool> HasTopicAsync(string key, CancellationToken ct) =>
        db.Topics.AnyAsync(t => t.Key == key, ct);

    public Task<Result<TopicRecord>> SaveTopicAsync(
        TopicRecord record,
        CancellationToken ct,
        int expectedRevision = 0)
    {
        return WriteAsync(() => StageTopicAsync(record, expectedRevision, ct), ct);
    }

    public Task<Result<string>> DeleteTopicAsync(string key, CancellationToken ct)
    {
        return WriteAsync(async () =>
        {
            if (await db.Articles.AnyAsync(a => a.Topic == key && a.Status != ArticleStatus.Archived, ct))
                return TopicInUse();
            try
            {
                await db.Topics.Where(t => t.Key == key).ExecuteDeleteAsync(ct);
            }
            catch (Exception exception) when (
                BlogConstraintErrors.ConstraintOf(exception) == "fk_articles_live_topic")
            {
                // A story took the topic after the check above.
                return TopicInUse();
            }

            return Result<string>.Ok(key);
        }, ct);
    }

    public Task<SiteSettingsRecord?> FindSettingsAsync(CancellationToken ct) =>
        db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == SiteSettingsService.SettingsId, ct);

    public Task<Result<SiteSettingsRecord>> SaveSettingsAsync(
        SiteSettingsRecord record,
        int expectedRevision,
        CancellationToken ct)
    {
        return WriteAsync(async () => await MoveFeaturedSlugAsync(record, ct) is { } refused
            ? Result<SiteSettingsRecord>.Fail(refused)
            : await StageSettingsAsync(record, expectedRevision, ct), ct);
    }

    public Task<MediaBlobRecord?> FindMediaAsync(string sha256, CancellationToken ct) =>
        db.MediaBlobs.AsNoTracking().FirstOrDefaultAsync(m => m.Sha256 == sha256, ct);

    public async Task<IReadOnlyList<MediaBlobRecord>> GetMediaAsync(CancellationToken ct) =>
        await db.MediaBlobs.AsNoTracking().OrderByDescending(m => m.StoredAt).ToListAsync(ct);

    public async Task<IReadOnlyList<MediaBlobRecord>> GetMediaBySha256Async(
        IReadOnlyCollection<string> sha256s,
        CancellationToken ct)
    {
        var asked = sha256s.Distinct(StringComparer.Ordinal).ToList();
        if (asked.Count == 0) return [];
        return await db.MediaBlobs.AsNoTracking().Where(m => asked.Contains(m.Sha256)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> GetMissingMediaAsync(
        IReadOnlyCollection<string> sha256s,
        CancellationToken ct)
    {
        var asked = sha256s.Distinct(StringComparer.Ordinal).ToList();
        if (asked.Count == 0) return [];
        var held = await db.MediaBlobs.Where(m => asked.Contains(m.Sha256)).Select(m => m.Sha256).ToListAsync(ct);
        return asked.Except(held, StringComparer.Ordinal).ToList();
    }

    public async Task<bool> IsMediaPublicAsync(string sha256, CancellationToken ct)
    {
        if (await db.Articles.AnyAsync(
                a => a.Status == ArticleStatus.Published
                    && EF.Property<string?>(a, ArticleColumns.CoverSha256) == sha256,
                ct))
            return true;
        if (await FindSettingsAsync(ct) is not { } settings) return false;
        var site = BlogJson.Read<SiteSettings>(settings.Json);
        return site.LogoSha256 == sha256 || site.HeroSha256 == sha256 || site.BandSha256 == sha256;
    }

    public async Task SaveMediaAsync(MediaBlobRecord record, CancellationToken ct)
    {
        if (await db.MediaBlobs.AnyAsync(m => m.Sha256 == record.Sha256, ct)) return;
        await AddIfAbsentAsync(record, "pk_media_blobs", ct);
    }

    public async Task<IReadOnlyList<MediaBlobRecord>> GetMediaWithoutFileAsync(CancellationToken ct) =>
        await db.MediaBlobs.AsNoTracking().Where(m => m.FileId == null).ToListAsync(ct);

    public async Task SetMediaFileAsync(string sha256, string fileId, CancellationToken ct)
    {
        await db.MediaBlobs.Where(m => m.Sha256 == sha256)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.FileId, fileId), ct);
        db.ChangeTracker.Clear();
    }

    public async Task SaveMediaWithEditAsync(MediaBlobRecord record, MediaEditRecord edit, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await SaveMediaAsync(record, ct);
        if (!await db.MediaEdits.AnyAsync(e => e.Id == edit.Id, ct))
            await AddIfAbsentAsync(edit, "pk_media_edits", ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<MediaEditRecord>> GetMediaEditsAsync(string sha, CancellationToken ct) =>
        await db.MediaEdits.AsNoTracking()
            .Where(e => e.Sha256 == sha)
            .OrderByDescending(e => e.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

    /// <summary>Runs one write in a transaction; a refusal or a lost race commits nothing and tracks nothing.</summary>
    private async Task<Result<T>> WriteAsync<T>(Func<Task<Result<T>>> stage, CancellationToken ct) where T : notnull
    {
        db.ChangeTracker.Clear();
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var staged = await stage();
            if (staged is Result<T>.Failure) return staged;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return staged;
        }
        catch (Exception exception) when (BlogConstraintErrors.TryMap(exception) is { } refused)
        {
            return Result<T>.Fail(refused);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>Inserts a row unless another save stored the same key first.</summary>
    private async Task AddIfAbsentAsync<T>(T row, string key, CancellationToken ct) where T : class
    {
        db.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (BlogConstraintErrors.ConstraintOf(exception) == key)
        {
            // The key names the row's content, so the row already stored is this one.
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private async Task<Result<TopicRecord>> StageTopicAsync(
        TopicRecord record,
        int expectedRevision,
        CancellationToken ct)
    {
        var current = await db.Topics.FirstOrDefaultAsync(t => t.Key == record.Key, ct);
        if ((current?.Revision ?? 0) != expectedRevision)
            return Result<TopicRecord>.Fail(
                BlogErrors.Conflict("The topic was saved elsewhere. Reload before saving."));
        if (current is null)
        {
            record.Revision = 1;
            db.Topics.Add(record);
            return Result<TopicRecord>.Ok(record);
        }

        current.Revision += 1;
        current.SortOrder = record.SortOrder;
        current.Json = record.Json;
        return Result<TopicRecord>.Ok(current);
    }

    private async Task<Result<SiteSettingsRecord>> StageSettingsAsync(
        SiteSettingsRecord record,
        int expectedRevision,
        CancellationToken ct)
    {
        var current = await db.Settings.FirstOrDefaultAsync(s => s.Id == record.Id, ct);
        if ((current?.Revision ?? 0) != expectedRevision)
            return Result<SiteSettingsRecord>.Fail(
                BlogErrors.Conflict("Settings were saved elsewhere. Reload before saving."));
        if (current is null)
        {
            record.Revision = 1;
            db.Settings.Add(record);
            return Result<SiteSettingsRecord>.Ok(record);
        }

        current.Revision += 1;
        current.Json = record.Json;
        return Result<SiteSettingsRecord>.Ok(current);
    }

    private async Task<Result<ArticleRecord>> StageInsertAsync(
        ArticleRecord record,
        string summary,
        CancellationToken ct)
    {
        if (await db.Articles.AnyAsync(a => a.Slug == record.Slug, ct))
            return SlugTaken(record.Slug);
        await ForgetFormerSlugAsync(record.Slug, ct);
        db.Articles.Add(record);
        db.ArticleRevisions.Add(Snapshot(record, summary));
        return Result<ArticleRecord>.Ok(record);
    }

    private async Task<Result<ArticleRecord>> StageUpdateAsync(ArticleUpdateModel update, CancellationToken ct)
    {
        var record = update.Record;
        if (await db.Articles.FirstOrDefaultAsync(a => a.Id == record.Id, ct) is not { } current)
            return Result<ArticleRecord>.Fail(BlogErrors.NotFound("Story"));
        if (current.Revision != update.ExpectedRevision)
            return Result<ArticleRecord>.Fail(BlogErrors.Conflict(
                $"The story was saved elsewhere (now revision {current.Revision}). Reload before saving."));
        var former = current.Slug;
        if (former != record.Slug)
        {
            if (await db.Articles.AnyAsync(a => a.Slug == record.Slug, ct)) return SlugTaken(record.Slug);
            await db.Database.ExecuteSqlRawAsync(TakeForRename, [record.Id], ct);
        }

        await MoveLinksAsync(record, ct);
        current.Slug = record.Slug;
        current.Topic = record.Topic;
        current.Status = record.Status;
        current.PublishAt = record.PublishAt;
        current.PublishedAt = record.PublishedAt;
        current.Revision = update.ExpectedRevision + 1;
        current.UpdatedAt = record.UpdatedAt;
        current.Json = record.Json;
        db.ArticleRevisions.Add(Snapshot(current, update.Summary));
        if (former != current.Slug) await StageRenameAsync(current, former, ct);
        return Result<ArticleRecord>.Ok(current);
    }

    /// <summary>Moves a story's links to the addresses their stories hold now, and holds those meanwhile.</summary>
    private async Task MoveLinksAsync(ArticleRecord record, CancellationToken ct)
    {
        var links = BlogJson.Read<StoryLinks>(record.Json);
        var asked = links.RelatedSlugs.Concat(links.TextileSlugs).Distinct(StringComparer.Ordinal).ToArray();
        if (asked.Length == 0) return;
        var current = await HoldCurrentSlugsAsync(asked, ct);
        if (current.All(link => link.Key == link.Value)) return;

        var document = BlogJson.Read<ArticleDocument>(record.Json);
        record.Json = BlogJson.Write(document with
        {
            RelatedSlugs = Moved(document.RelatedSlugs, current),
            TextileSlugs = Moved(document.TextileSlugs, current),
        });
    }

    /// <summary>Moves the featured story to the address it holds now, and holds that until the save ends.</summary>
    /// <returns>The refusal of an address no story ever held; none otherwise.</returns>
    private async Task<AppError?> MoveFeaturedSlugAsync(SiteSettingsRecord record, CancellationToken ct)
    {
        var site = BlogJson.Read<SiteSettings>(record.Json);
        if (site.FeaturedSlug is not { } asked) return null;
        if (!(await HoldCurrentSlugsAsync([asked], ct)).TryGetValue(asked, out var current))
            return BlogErrors.Invalid($"Featured story '{asked}' does not exist. Choose another, or none.");
        if (current != asked) record.Json = BlogJson.Write(site with { FeaturedSlug = current });
        return null;
    }

    /// <summary>Finds the current address behind each one asked for, and holds it until the save ends.</summary>
    /// <returns>The current addresses by the one asked for; one no story ever held is absent.</returns>
    private async Task<IReadOnlyDictionary<string, string>> HoldCurrentSlugsAsync(string[] asked, CancellationToken ct)
    {
        var current = (await HoldAsync(HoldBySlug, asked, ct))
            .ToDictionary(story => story.Slug, story => story.Slug, StringComparer.Ordinal);
        var left = asked.Where(slug => !current.ContainsKey(slug)).ToList();
        if (left.Count == 0) return current;

        var formers = await db.ArticleSlugs.AsNoTracking().Where(former => left.Contains(former.Slug)).ToListAsync(ct);
        if (formers.Count == 0) return current;
        var ids = formers.Select(former => former.ArticleId).Distinct().ToArray();
        var renamed = (await HoldAsync(HoldById, ids, ct)).ToDictionary(story => story.Id, story => story.Slug);
        foreach (var former in formers) current[former.Slug] = renamed[former.ArticleId];
        return current;
    }

    /// <summary>Reads stories by one of the queries that hold them, given the keys to find them by.</summary>
    private Task<List<ArticleRecord>> HoldAsync(string query, object keys, CancellationToken ct) =>
        RelationalQueryableExtensions.FromSqlRaw(db.Articles, query, keys).AsNoTracking().ToListAsync(ct);

    /// <summary>Keeps a renamed story's old address and moves every link from it to the new one.</summary>
    private async Task StageRenameAsync(ArticleRecord renamed, string former, CancellationToken ct)
    {
        await ForgetFormerSlugAsync(renamed.Slug, ct);
        await ForgetFormerSlugAsync(former, ct);
        db.ArticleSlugs.Add(new ArticleSlugRecord
        {
            Slug = former,
            ArticleId = renamed.Id,
            ReplacedAt = renamed.UpdatedAt,
        });

        var moved = new Dictionary<string, string>(StringComparer.Ordinal) { [former] = renamed.Slug };
        var related = BlogJson.Write(new { relatedSlugs = new[] { former } });
        var textiles = BlogJson.Write(new { textileSlugs = new[] { former } });
        var linking = await db.Articles
            .Where(a => a.Id != renamed.Id
                && (EF.Functions.JsonContains(a.Json, related) || EF.Functions.JsonContains(a.Json, textiles)))
            .ToListAsync(ct);
        foreach (var story in linking)
        {
            var document = BlogJson.Read<ArticleDocument>(story.Json);
            story.Json = BlogJson.Write(document with
            {
                RelatedSlugs = Moved(document.RelatedSlugs, moved),
                TextileSlugs = Moved(document.TextileSlugs, moved),
            });
            story.Revision += 1;
            story.UpdatedAt = renamed.UpdatedAt;
            db.ArticleRevisions.Add(Snapshot(story, $"Linked '{renamed.Slug}', renamed from '{former}'"));
        }

        if (await db.Settings.FirstOrDefaultAsync(s => s.Id == SiteSettingsService.SettingsId, ct) is not { } settings)
            return;
        var site = BlogJson.Read<SiteSettings>(settings.Json);
        if (site.FeaturedSlug != former) return;
        settings.Json = BlogJson.Write(site with { FeaturedSlug = renamed.Slug });
        settings.Revision += 1;
    }

    /// <summary>Removes an address from the former ones, before a story takes it or leaves it again.</summary>
    private async Task ForgetFormerSlugAsync(string slug, CancellationToken ct)
    {
        await db.ArticleSlugs.Where(former => former.Slug == slug).ExecuteDeleteAsync(ct);
    }

    /// <summary>The part of a story's document that names other stories.</summary>
    private sealed record StoryLinks
    {
        public IReadOnlyList<string> RelatedSlugs { get; init; } = [];
        public IReadOnlyList<string> TextileSlugs { get; init; } = [];
    }

    private static List<string> Moved(IReadOnlyList<string> slugs, IReadOnlyDictionary<string, string> current)
    {
        return slugs.Select(slug => current.GetValueOrDefault(slug, slug)).Distinct(StringComparer.Ordinal).ToList();
    }

    private static Result<ArticleRecord> SlugTaken(string slug)
    {
        return Result<ArticleRecord>.Fail(BlogErrors.Conflict($"Another story already uses '{slug}'."));
    }

    private static Result<string> TopicInUse()
    {
        return Result<string>.Fail(BlogErrors.Conflict("Move or archive the stories in this topic first."));
    }

    private static ArticleRevisionRecord Snapshot(ArticleRecord record, string summary) => new()
    {
        Id = Guid.NewGuid(),
        ArticleId = record.Id,
        Revision = record.Revision,
        SavedAt = record.UpdatedAt,
        Summary = summary,
        Json = record.Json,
    };
}
