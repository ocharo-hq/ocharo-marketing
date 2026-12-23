using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Domain.Blog;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoBlog.Application.Blog.Services;

/// <summary>Content-addressed image storage with a web preview per image.</summary>
public interface IMediaStore
{
    /// <summary>Stores bytes once per SHA-256 (idempotent) and returns the index row; refuses an empty, oversized or
    /// unreadable image, and a call WoD Files refuses.</summary>
    Task<Result<MediaBlobRecord>> StoreAsync(byte[] bytes, string fileName, CancellationToken ct);

    /// <summary>Stores an edited derivative once per SHA-256 together with its immutable receipt; refuses as
    /// <see cref="StoreAsync"/> does, and a receipt that names other bytes.</summary>
    Task<Result<MediaBlobRecord>> StoreEditedAsync(
        byte[] bytes,
        string fileName,
        MediaEditRecord edit,
        CancellationToken ct);

    /// <summary>Opens a stored file for a media route: a Files link to redirect to, or bytes, or none.</summary>
    /// <param name="sha256">The file's SHA-256.</param>
    /// <param name="width">One of <see cref="MediaPreview.Widths"/> for a WebP copy; none for the original.</param>
    /// <param name="ct">The cancellation token.</param>
    Task<MediaContent?> OpenAsync(string sha256, int? width, CancellationToken ct);

    /// <summary>Reads a stored file's bytes on the server; none when they are gone.</summary>
    /// <param name="record">The stored file.</param>
    /// <param name="width">One of <see cref="MediaPreview.Widths"/> for a WebP copy; none for the original.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <remarks>Asks no database, so several reads may run at once.</remarks>
    Task<Stream?> ReadAsync(MediaBlobRecord record, int? width, CancellationToken ct);

    /// <summary>Records another Ocharo app's WoD Files file under its SHA-256 by attaching Editorial's reference to
    /// it, with no bytes downloaded or uploaded (research/files-adoption.md #11). A row that already has a file id is
    /// returned
    /// as it is. Null when this run keeps no Files, or the file is gone or holds other bytes, so the caller copies
    /// instead.</summary>
    Task<MediaBlobRecord?> ReferenceAsync(string sha256, string fileId, string fileName, CancellationToken ct);
}

/// <summary>Where one stored file's bytes come from: a short-lived WoD Files link to redirect to
/// (<paramref name="Location"/>), or a stream from the local blob folder (<paramref name="Content"/>).</summary>
/// <param name="Record">The stored file.</param>
/// <param name="ContentType">The type the bytes carry: the original's, or WebP for a preview.</param>
/// <param name="Location">The Files link, valid for <see cref="LinkLifetime"/>; none for local bytes.</param>
/// <param name="Content">The local bytes; none for a Files link.</param>
public sealed record MediaContent(MediaBlobRecord Record, string ContentType, Uri? Location, Stream? Content)
{
    /// <summary>How long a Files link stays valid; a cached redirect must expire before it.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);
}

/// <summary>The web copies of a stored image: WebP, upright and without the original's metadata.</summary>
public static class MediaPreview
{
    /// <summary>Holds the width of the copy a page shows when no narrower one fits, in pixels.</summary>
    public const int WidestWidth = 1400;

    /// <summary>Holds the widths a copy exists in, narrowest first; the sizes WoD Files names s2, s4 and s5.</summary>
    public static IReadOnlyList<int> Widths { get; } = [480, 900, WidestWidth];
}

/// <summary>Read-only access to the Ocharo Catalogue public feed; an unavailable catalogue yields an empty
/// list.</summary>
public interface ICatalogueFeed
{
    Task<IReadOnlyList<CatalogueProduct>> GetProductsAsync(CancellationToken ct);

    /// <summary>Reads the release afresh, so a withdrawal shows at once.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="locale">The content language to read the release in.</param>
    /// <returns>The release; its status tells a withdrawn one from one that could not be read.</returns>
    Task<CatalogueSnapshot> GetCatalogueAsync(CancellationToken ct, string locale = "en");

    /// <summary>Reads the release as it stood within the last minute.</summary>
    /// <param name="locale">The content language to read the release in.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The release; its status tells a withdrawn one from one that could not be read.</returns>
    /// <remarks>Never use for a catalogue route, which must show a withdrawal at once.</remarks>
    Task<CatalogueSnapshot> GetRecentCatalogueAsync(string locale, CancellationToken ct)
    {
        return GetCatalogueAsync(ct, locale);
    }

    /// <summary>Downloads a catalogue image (for static export); null when unavailable.</summary>
    Task<byte[]?> DownloadAsync(string url, CancellationToken ct);
}

/// <summary>The published Ocharo brand kit as the blog uses it: the on-light logo file and the public links.
/// <paramref name="LogoFileId"/> names the WoD Files file Brand keeps the logo in; none while Brand keeps it
/// locally.</summary>
public sealed record BrandSnapshot(int Release, string? LogoSha256, string? LogoUrl, IReadOnlyList<SiteLink> Links,
    BrandEvent? Event =
    null,
    string? LogoFileId = null);

/// <summary>An active brand appearance's event badge: shown beside the logo on live pages until
/// <see cref="EndsAt"/>.</summary>
public sealed record BrandEvent(string Name, string Label, string Url, DateTimeOffset EndsAt);

/// <summary>Read-only access to the Ocharo Brand service; null when it is not configured or unreachable.</summary>
public interface IBrandKit
{
    /// <summary>Reads the published brand kit as it stood within the last minute.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The published kit, or <c>null</c> when Brand is not configured or cannot be read.</returns>
    Task<BrandSnapshot?> GetAsync(CancellationToken ct);

    /// <summary>Downloads a brand file (the logo is copied into the blog's media store when it cannot be referenced in
    /// WoD Files); null when unavailable.</summary>
    Task<byte[]?> DownloadAsync(string url, CancellationToken ct);
}
