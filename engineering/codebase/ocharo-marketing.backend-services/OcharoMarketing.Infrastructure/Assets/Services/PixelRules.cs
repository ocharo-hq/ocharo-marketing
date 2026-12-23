using SkiaSharp;

namespace OcharoMarketing.Infrastructure.Assets.Services;

/// <summary>Holds the most pixels a picture may name in its header, which bounds the memory a decode takes.</summary>
internal static class PixelRules
{
    /// <summary>The most pixels of a stored picture, in millions.</summary>
    public const int MaximumMegapixels = 40;

    /// <summary>Tells whether a picture's own size is above the limit, whatever smaller size it decodes to.</summary>
    /// <param name="picture">The size the header names.</param>
    public static bool IsTooLarge(SKImageInfo picture) =>
        (long)picture.Width * picture.Height > MaximumMegapixels * 1_000_000L;

    /// <summary>Tells whether a file's header names a picture above the limit; false when it has none.</summary>
    /// <param name="bytes">The file.</param>
    public static bool IsTooLarge(byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);

        return codec is not null && IsTooLarge(codec.Info);
    }
}
