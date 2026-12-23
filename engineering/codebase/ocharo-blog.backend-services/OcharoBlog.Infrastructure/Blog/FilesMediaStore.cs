using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;
using WoD.Sdk.Beta.Be.Files;
using WoD.Sdk.Beta.Be.Files.References;
using WoD.Sdk.Beta.Be.Files.Store;
using WoD.Sdk.Beta.Be.Files.Uploads;
using WoD.Sdk.Beta.Be.Files.Urls;

namespace OcharoBlog.Infrastructure.Blog;

/// <summary>The names Editorial's files carry in WoD Files, the same the migration manifest gives the files it
/// moves.</summary>
public static class BlogFiles
{
    /// <summary>The app every Editorial file belongs to: Editorial's Identity client id, so Files applies one
    /// policy.</summary>
    public const string AppId = "editorial";

    /// <summary>The record type of the reference that keeps a stored file alive; its record id is the
    /// SHA-256.</summary>
    public const string MediaReference = "editorial.media";

    /// <summary>The Files sizes that hold <see cref="MediaPreview.Widths"/>: 480, 900 and 1400 pixels wide.</summary>
    public static IReadOnlyList<string> PreviewPresets { get; } = ["s2", "s4", "s5"];
}

/// <summary>Keeps images in WoD Files, once per SHA-256, and links to them for a short time.</summary>
/// <remarks>Described in <c>engineering/architecture/blog/architecture.md</c>, section Media.</remarks>
public sealed class FilesMediaStore(
    IBlogRepository repository,
    IFileUploadsBroker uploads,
    IFileReferencesBroker references,
    IFileUrlsBroker urls,
    IFileStoreBroker store,
    MediaStore local,
    IOptions<BlogOptions> options,
    TimeProvider time,
    MediaRenditions renditions,
    IMemoryCache cache) : IMediaStore
{
    public Task<Result<MediaBlobRecord>> StoreAsync(byte[] bytes, string fileName, CancellationToken ct)
    {
        return StoreCoreAsync(bytes, fileName, null, ct);
    }

    public Task<Result<MediaBlobRecord>> StoreEditedAsync(
        byte[] bytes,
        string fileName,
        MediaEditRecord edit,
        CancellationToken ct)
    {
        return StoreCoreAsync(bytes, fileName, edit, ct);
    }

    private async Task<Result<MediaBlobRecord>> StoreCoreAsync(
        byte[] bytes,
        string fileName,
        MediaEditRecord? edit,
        CancellationToken ct)
    {
        if (MediaInput.Check(bytes, edit, options.Value.MaximumImageBytes).IsFailure(out var error, out var image))
            return Result<MediaBlobRecord>.Fail(error);
        var (info, sha) = image;
        var existing = await repository.FindMediaAsync(sha, ct);
        if (existing is { FileId: not null })
            return Result<MediaBlobRecord>.Ok(await WithReceiptAsync(existing, edit, ct));

        Result<FileModel> uploaded;
        await using (var content = new MemoryStream(bytes, false))
        {
            var spec = new UploadSpec
            {
                Name = $"{sha[..16]}.{MediaInput.Extension(info.ContentType)}",
                ContentType = info.ContentType,
                AppId = BlogFiles.AppId,
                IdempotencyKey = $"{BlogFiles.MediaReference}:{sha}",
                VariantPresets = BlogFiles.PreviewPresets,
            };
            uploaded = await uploads.UploadAsync(content, spec, ct);
        }
        if (uploaded.IsFailure(out error, out var file))
            return Result<MediaBlobRecord>.Fail(Refusal(error));
        var reference = new FileReference(BlogFiles.MediaReference, sha);
        if (await references.AttachAsync(file.Id, reference, ct) is Result.Failure attachFailure)
            return Result<MediaBlobRecord>.Fail(Refusal(attachFailure.Error));

        if (existing is not null)
        {
            await repository.SetMediaFileAsync(sha, file.Id.ToString(), ct);
            existing.FileId = file.Id.ToString();
            return Result<MediaBlobRecord>.Ok(await WithReceiptAsync(existing, edit, ct));
        }

        var record = new MediaBlobRecord
        {
            Sha256 = sha,
            FileName = MediaInput.SafeName(fileName),
            ContentType = info.ContentType,
            ByteLength = bytes.LongLength,
            FileId = file.Id.ToString(),
            Width = info.Width,
            Height = info.Height,
            StoredAt = time.GetUtcNow(),
        };
        if (edit is null) await repository.SaveMediaAsync(record, ct);
        else await repository.SaveMediaWithEditAsync(record, edit, ct);
        return Result<MediaBlobRecord>.Ok(record);
    }

    public async Task<MediaContent?> OpenAsync(string sha256, int? width, CancellationToken ct)
    {
        if (!MediaInput.IsSha256(sha256)) return null;
        var record = await repository.FindMediaAsync(sha256, ct);
        if (record is null) return null;
        // Files answers a width with the original when it made no variant, and an original keeps its metadata.
        if (record.FileId is null
            || !FileId.TryParse(record.FileId, out var id)
            || width is not null && !await HasVariantsAsync(id, ct))
        {
            return await ReadAsync(record, width, ct) is { } content
                ? new MediaContent(record, MediaInput.ServedType(record, width), null, content)
                : null;
        }

        var spec = new UrlSpec
        {
            Lifetime = MediaContent.LinkLifetime,
            Width = width is { } asked ? Math.Min(asked, MediaInput.PreviewSize(options.Value)) : null,
        };
        var link = Unwrap(await urls.IssueAsync(id, spec, ct));
        return new MediaContent(record, MediaInput.ServedType(record, width), link.Url, null);
    }

    /// <summary>Tells whether Files made a smaller copy of an image as it was uploaded, which never changes.</summary>
    private async Task<bool> HasVariantsAsync(FileId id, CancellationToken ct)
    {
        var key = $"editorial.media.variants.{id}";
        if (cache.TryGetValue(key, out bool known)) return known;

        var hasVariants = Unwrap(await store.GetAsync(id, ct)).Variants.Count > 0;
        cache.Set(key, hasVariants, VariantsLifetime);
        return hasVariants;
    }

    /// <summary>Holds how long the answer about a file's variants is kept.</summary>
    private static readonly TimeSpan VariantsLifetime = TimeSpan.FromHours(6);

    /// <summary>Reads an original from Files; a copy is made here, since Files gives its variants as links.</summary>
    public async Task<Stream?> ReadAsync(MediaBlobRecord record, int? width, CancellationToken ct)
    {
        if (record.FileId is null || !FileId.TryParse(record.FileId, out var id))
            return await local.ReadAsync(record, width, ct);

        return width is { } asked
            ? await renditions.OpenAsync(record.Sha256, asked, token => ReadOriginalAsync(id, token), ct)
            : await ReadOriginalAsync(id, ct);
    }

    private async Task<Stream?> ReadOriginalAsync(FileId id, CancellationToken ct)
    {
        var opened = await store.OpenReadAsync(id, null, ct);
        return opened is Result<FileContent>.Failure { Error.Type: AppErrorType.NotFound }
            ? null
            : Unwrap(opened).Content;
    }

    public async Task<MediaBlobRecord?> ReferenceAsync(
        string sha256,
        string fileId,
        string fileName,
        CancellationToken ct)
    {
        if (!MediaInput.IsSha256(sha256) || !FileId.TryParse(fileId, out var id)) return null;
        var existing = await repository.FindMediaAsync(sha256, ct);
        if (existing is { FileId: not null }) return existing;

        // Files checks references and links per tenant only, so Editorial may hold one on another Ocharo app's file.
        var found = await store.GetAsync(id, ct);
        if (found is Result<FileModel>.Failure { Error.Type: AppErrorType.NotFound }) return null;
        var file = Unwrap(found);
        if (file.Sha256 != sha256 || file.State != FileState.Ready || file.DeletedAtUtc is not null) return null;
        Unwrap(await references.AttachAsync(file.Id, new FileReference(BlogFiles.MediaReference, sha256), ct));

        if (existing is not null)
        {
            await repository.SetMediaFileAsync(sha256, file.Id.ToString(), ct);
            existing.FileId = file.Id.ToString();
            return existing;
        }

        var record = new MediaBlobRecord
        {
            Sha256 = sha256,
            FileName = MediaInput.SafeName(fileName),
            ContentType = file.ContentType,
            ByteLength = file.Size,
            FileId = file.Id.ToString(),
            StoredAt = time.GetUtcNow(),
        };
        await repository.SaveMediaAsync(record, ct);
        return record;
    }

    /// <summary>Keeps an edited derivative's receipt beside the file it describes.</summary>
    private async Task<MediaBlobRecord> WithReceiptAsync(
        MediaBlobRecord record,
        MediaEditRecord? edit,
        CancellationToken ct)
    {
        if (edit is not null) await repository.SaveMediaWithEditAsync(record, edit, ct);
        return record;
    }

    /// <summary>Returns a Files call's value on a read path. The read contract answers a value or none, so a refusal
    /// leaves through the SDK's error bridge, which the mediator turns back into the request's failure.</summary>
    private static T Unwrap<T>(Result<T> result) where T : notnull
    {
        return result.Match(value => value, error => throw Refusal(error).ToException());
    }

    /// <summary>Unwraps a Files call that answers no value, as <see cref="Unwrap{T}"/> does.</summary>
    private static void Unwrap(Result result)
    {
        if (result is Result.Failure failure) throw Refusal(failure.Error).ToException();
    }

    /// <summary>Maps a failure WoD Files answered to the error Editorial refuses its request with.</summary>
    private static AppError Refusal(AppError error)
    {
        return error.Type switch
        {
            AppErrorType.Validation => BlogErrors.Invalid(error.Message),
            AppErrorType.NotFound => BlogErrors.FileGone(),
            AppErrorType.ExternalUnavailable => BlogErrors.Unavailable("WoD Files is unavailable; try again shortly."),
            _ => BlogErrors.FilesRefused($"WoD Files refused the call: {error.Message}"),
        };
    }
}

/// <summary>Fills the file id of each file stored before Files from the files the migration moved: every Editorial file
/// in
/// Files, matched by SHA-256 (Files t9 #5 step 6). Runs at boot as Editorial itself; a file the migration has not moved
/// yet keeps reading from the local blob folder.</summary>
public sealed class FilesMediaBackfill(IBlogRepository repository, IFileStoreBroker files, SqliteImportGate gate,
    ILogger<FilesMediaBackfill> logger)
{
    public async Task RunAsync(CancellationToken ct)
    {
        if (gate.Holds("the Files id backfill", logger)) return;
        var waiting =
            (await repository.GetMediaWithoutFileAsync(ct))
                .Select(record => record.Sha256)
                .ToHashSet(StringComparer.Ordinal);
        if (waiting.Count == 0) return;

        var filled = 0;
        string? cursor = null;
        do
        {
            var page =
                await files.ListAsync(
                    new FileQuery { AppId = BlogFiles.AppId, Cursor = cursor, Limit = FilesConstants.MaxPageSize },
                    ct);
            if (page is Result<FilePage>.Failure failure)
            {
                logger.LogWarning(
                    "Editorial's file ids stay unfilled: WoD Files answered {Type}: {Message}",
                    failure.Error.Type,
                    failure.Error.Message);
                return;
            }
            var (items, next) =
                page is Result<FilePage>.Success success ? (success.Value.Items, success.Value.NextCursor) : ([], null);
            foreach (var file in items.Where(file => waiting.Remove(file.Sha256)))
            {
                await repository.SetMediaFileAsync(file.Sha256, file.Id.ToString(), ct);
                filled++;
            }
            cursor = next;
        }
        while (cursor is not null && waiting.Count > 0);

        if (filled > 0 || waiting.Count > 0)
            logger.LogInformation(
                "Editorial filled {Filled} file ids from WoD Files; {Waiting} still read from the local blob folder.",
                filled,
                waiting.Count);
    }
}
