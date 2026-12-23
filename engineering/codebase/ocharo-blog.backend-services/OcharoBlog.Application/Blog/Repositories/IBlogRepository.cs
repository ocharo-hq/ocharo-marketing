using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Domain.Blog;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoBlog.Application.Blog.Repositories;

/// <summary>Durable blog state; saves are revision-checked, a stale one refused as a conflict.</summary>
/// <remarks>A story is saved with its links at the addresses the linked stories hold when it commits.</remarks>
public interface IBlogRepository
{
    Task<IReadOnlyList<ArticleRecord>> GetArticlesAsync(CancellationToken ct);

    /// <summary>Gets the published stories, newest first.</summary>
    /// <param name="publication">The publication a story must belong to; none for any.</param>
    /// <param name="language">The language a story must be in; none for any.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<IReadOnlyList<ArticleRecord>> GetPublishedArticlesAsync(
        string? publication,
        string? language,
        CancellationToken ct);

    /// <summary>Gets the scheduled stories whose time has come, the earliest first.</summary>
    /// <param name="now">The instant a story's time must not be after.</param>
    /// <param name="skipped">The ids of the stories to leave out.</param>
    /// <param name="limit">The most stories to return.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<IReadOnlyList<ArticleRecord>> GetDueArticlesAsync(
        DateTimeOffset now,
        IReadOnlyCollection<Guid> skipped,
        int limit,
        CancellationToken ct);

    Task<ArticleRecord?> FindArticleAsync(Guid id, CancellationToken ct);
    Task<ArticleRecord?> FindArticleBySlugAsync(string slug, CancellationToken ct);

    /// <summary>Gets the stories behind addresses, current or former, by the address asked for.</summary>
    /// <param name="slugs">The addresses; one no story ever held is absent from the result.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<IReadOnlyDictionary<string, ArticleRecord>> GetArticlesBySlugAsync(
        IReadOnlyCollection<string> slugs,
        CancellationToken ct);

    /// <summary>Finds the published story that held an address before its rename.</summary>
    /// <param name="slug">The former address.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<ArticleRecord?> FindPublishedArticleByFormerSlugAsync(string slug, CancellationToken ct);

    /// <summary>Tells whether a story that is not archived is the group's edition in a language.</summary>
    /// <param name="translationKey">The group's key, or the address of a story that has no group yet.</param>
    /// <param name="language">The edition's language.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<bool> HasEditionAsync(string translationKey, string language, CancellationToken ct);

    /// <summary>Tells whether any story, archived ones included, belongs to a translation group.</summary>
    /// <param name="translationKey">The group's key.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<bool> HasTranslationGroupAsync(string translationKey, CancellationToken ct);

    /// <summary>Inserts a story with its first revision; refuses a slug another story holds.</summary>
    Task<Result<ArticleRecord>> InsertArticleAsync(ArticleRecord record, string summary, CancellationToken ct);

    /// <summary>Inserts a language edition and saves the source that joins its group.</summary>
    /// <param name="edition">The edition.</param>
    /// <param name="summary">The edition's first line of history.</param>
    /// <param name="source">The source's next revision; none when it is in the group already.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<Result<ArticleRecord>> InsertEditionAsync(
        ArticleRecord edition,
        string summary,
        ArticleUpdateModel? source,
        CancellationToken ct);

    /// <summary>Stores an empty blog's topics, stories and settings in one transaction; counts the stories.</summary>
    /// <param name="seed">The content.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<Result<int>> InsertSeedAsync(BlogSeedModel seed, CancellationToken ct);

    /// <summary>Saves a story's next revision; refuses a missing story, a stale revision or a taken slug.</summary>
    /// <remarks>A new slug keeps the old one as a former address and moves every link to it.</remarks>
    Task<Result<ArticleRecord>> UpdateArticleAsync(
        ArticleRecord record,
        int expectedRevision,
        string summary,
        CancellationToken ct);

    /// <summary>Takes over the renames v0.1.18 made on this schema: former addresses and the links to them.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>How many addresses and links it changed; 0 when nothing was left to take over.</returns>
    Task<int> AdoptEarlierRenamesAsync(CancellationToken ct);

    /// <summary>Gets a story's saved revisions without their content, newest first.</summary>
    Task<IReadOnlyList<RevisionSummary>> GetRevisionSummariesAsync(Guid articleId, CancellationToken ct);
    Task<ArticleRevisionRecord?> FindRevisionAsync(Guid articleId, int revision, CancellationToken ct);

    Task<IReadOnlyList<TopicRecord>> GetTopicsAsync(CancellationToken ct);
    Task<bool> HasTopicAsync(string key, CancellationToken ct);

    /// <summary>Saves a topic's next revision; refuses a stale one.</summary>
    /// <param name="record">The topic.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="expectedRevision">The revision the change was made on; 0 for a topic that is new.</param>
    Task<Result<TopicRecord>> SaveTopicAsync(TopicRecord record, CancellationToken ct, int expectedRevision = 0);

    /// <summary>Deletes a topic and returns its key; refuses one a story that is not archived uses.</summary>
    Task<Result<string>> DeleteTopicAsync(string key, CancellationToken ct);

    Task<SiteSettingsRecord?> FindSettingsAsync(CancellationToken ct);

    /// <summary>Saves the settings' next revision; refuses a stale one, or a featured story that never was.</summary>
    /// <remarks>A featured story that was renamed is stored by its current address.</remarks>
    Task<Result<SiteSettingsRecord>> SaveSettingsAsync(
        SiteSettingsRecord record,
        int expectedRevision,
        CancellationToken ct);

    Task<MediaBlobRecord?> FindMediaAsync(string sha256, CancellationToken ct);
    Task<IReadOnlyList<MediaBlobRecord>> GetMediaAsync(CancellationToken ct);

    /// <summary>Gets the records of the given images; one the store does not hold is absent from the result.</summary>
    Task<IReadOnlyList<MediaBlobRecord>> GetMediaBySha256Async(
        IReadOnlyCollection<string> sha256s,
        CancellationToken ct);

    /// <summary>Gets which of the given images the store does not hold.</summary>
    Task<IReadOnlyList<string>> GetMissingMediaAsync(IReadOnlyCollection<string> sha256s, CancellationToken ct);

    /// <summary>Tells whether an image is a published story's cover or one of the site settings' images.</summary>
    Task<bool> IsMediaPublicAsync(string sha256, CancellationToken ct);

    /// <summary>Stores an image's record; one already stored stays as it is.</summary>
    Task SaveMediaAsync(MediaBlobRecord record, CancellationToken ct);
    /// <summary>The files stored before Files, which still have no file id.</summary>
    Task<IReadOnlyList<MediaBlobRecord>> GetMediaWithoutFileAsync(CancellationToken ct);
    /// <summary>Records the Files file that holds a stored file's bytes.</summary>
    Task SetMediaFileAsync(string sha256, string fileId, CancellationToken ct);
    /// <summary>Stores an edited image's record with its receipt; either one already stored stays as it is.</summary>
    Task SaveMediaWithEditAsync(MediaBlobRecord record, MediaEditRecord edit, CancellationToken ct);
    Task<IReadOnlyList<MediaEditRecord>> GetMediaEditsAsync(string sha, CancellationToken ct);
}
