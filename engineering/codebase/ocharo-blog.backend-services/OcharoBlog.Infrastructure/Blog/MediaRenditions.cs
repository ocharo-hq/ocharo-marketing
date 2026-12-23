using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog.Constants;
using WoD.Sdk.Beta.Be.Media.Images;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoBlog.Infrastructure.Blog;

/// <summary>Makes an image's WebP copies on this host, each once, and keeps them in the local blob folder.</summary>
/// <remarks>A copy is made from the pixels alone, so it never carries what an original's metadata tells.</remarks>
public sealed class MediaRenditions(IBlobRepository blobs, IImageService images, IOptions<BlogOptions> options)
{
    private const string ContentType = "image/webp";

    /// <summary>Bounds the originals decoded at once: a public page may ask for several new widths together.</summary>
    private static readonly SemaphoreSlim Decoding = new(2, 2);

    /// <summary>Names the blob of an image's widest copy, the one an upload writes at once.</summary>
    /// <param name="sha256">The image's SHA-256.</param>
    public static string WidestPath(string sha256)
    {
        return PathOf(sha256, MediaPreview.WidestWidth);
    }

    /// <summary>Opens an image's copy at a width, making it on the first ask; none without an original.</summary>
    /// <param name="sha256">The image's SHA-256.</param>
    /// <param name="width">One of <see cref="MediaPreview.Widths"/>.</param>
    /// <param name="original">Opens the original; none when its bytes are gone.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task<Stream?> OpenAsync(
        string sha256,
        int width,
        Func<CancellationToken, Task<Stream?>> original,
        CancellationToken ct)
    {
        if (await blobs.OpenReadAsync(PathOf(sha256, width), ct) is { } held) return held;

        await Decoding.WaitAsync(ct);
        try
        {
            // The one before may have made this very copy.
            if (await blobs.OpenReadAsync(PathOf(sha256, width), ct) is { } made) return made;
            if (await original(ct) is not { } source) return null;
            byte[] copy;
            await using (source) copy = await RenderAsync(source, width, ct);
            await SaveAsync(sha256, width, copy, ct);
            return new MemoryStream(copy, false);
        }
        finally
        {
            Decoding.Release();
        }
    }

    /// <summary>Makes and keeps the widest copy of an original just stored.</summary>
    /// <param name="sha256">The image's SHA-256.</param>
    /// <param name="bytes">The original's bytes.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task AddWidestAsync(string sha256, byte[] bytes, CancellationToken ct)
    {
        using var source = new MemoryStream(bytes, false);
        var copy = await RenderAsync(source, MediaPreview.WidestWidth, ct);
        await SaveAsync(sha256, MediaPreview.WidestWidth, copy, ct);
    }

    private static string PathOf(string sha256, int width)
    {
        var name = width == MediaPreview.WidestWidth ? sha256 : $"{sha256}-{width}";
        return $"previews/{sha256[..2]}/{name}.webp";
    }

    private async Task SaveAsync(string sha256, int width, byte[] copy, CancellationToken ct)
    {
        using var content = new MemoryStream(copy, false);
        await blobs.SaveAsync(PathOf(sha256, width), content, ContentType, ct);
    }

    private async Task<byte[]> RenderAsync(Stream source, int width, CancellationToken ct)
    {
        var bound = Math.Min(width, MediaInput.PreviewSize(options.Value));
        var spec = new ImageEditSpec
        {
            Resize = new ImageResizeSpec
            {
                Width = bound,
                // The widest copy bounds both sides; a narrower one is asked for by its width alone.
                Height = width == MediaPreview.WidestWidth ? bound : MediaBounds.MaxDimension,
                Fit = ImageFit.Max,
            },
            Output = new ImageOutputSpec { Format = ImageFormat.Webp, Quality = 84 },
        };
        return (await images.EditAsync(source, spec, ct)).Content;
    }
}
