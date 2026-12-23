using OcharoMarketing.Infrastructure.Assets.Extensions;
using SkiaSharp;

namespace OcharoMarketing.Infrastructure.Assets.Services;

/// <summary>Makes the small WebP a list shows instead of an original, and names its local blob.</summary>
internal static class AssetPreviews
{
    /// <summary>The media type of a preview.</summary>
    public const string ContentType = "image/webp";

    /// <summary>The longest edge of a preview, in pixels; sharp at 320 on a double-density screen.</summary>
    private const int LongestEdge = 640;

    private const int Quality = 80;

    /// <summary>Returns the local blob of an image's preview; the same bytes share one.</summary>
    /// <param name="sha256">The original's SHA-256.</param>
    public static string PathOf(string sha256) => $"previews/{sha256}-{LongestEdge}.webp";

    /// <summary>Makes a preview; none for bytes that are no image, or one above the pixel limit.</summary>
    /// <param name="original">The original's bytes.</param>
    public static byte[]? Make(byte[] original)
    {
        using var data = SKData.CreateCopy(original);
        using var codec = SKCodec.Create(data);
        // A progressive JPEG keeps all its pixels in memory even when it decodes to a smaller size.
        if (codec is null || PixelRules.IsTooLarge(codec.Info)) return null;
        var ratio = Math.Min(1f, (float)LongestEdge / Math.Max(codec.Info.Width, codec.Info.Height));
        // A JPEG decodes straight to a smaller size; twice the preview's keeps the last step sharp.
        var decoded = ratio < 0.5f ? codec.GetScaledDimensions(ratio * 2) : codec.Info.Size;
        using var colors = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Rgba8888, SKAlphaType.Premul, colors);
        using var bitmap = SKBitmap.Decode(codec, info);
        if (bitmap is null) return null;
        // An immutable bitmap shares its pixels with the image below instead of copying them.
        bitmap.SetImmutable();
        using var source = SKImage.FromBitmap(bitmap);
        using var preview = Draw(source, codec.EncodedOrigin, codec.Info.Size, ratio, colors);
        using var encoded = preview.Encode(SKEncodedImageFormat.Webp, Quality);
        return encoded.ToArray();
    }

    /// <summary>Draws the image upright at the preview's size.</summary>
    private static SKImage Draw(
        SKImage source,
        SKEncodedOrigin origin,
        SKSizeI original,
        float ratio,
        SKColorSpace colors)
    {
        var width = Math.Max(1, (int)MathF.Round(original.Width * ratio));
        var height = Math.Max(1, (int)MathF.Round(original.Height * ratio));
        var upright = origin.IsTurned() ? new SKSizeI(height, width) : new SKSizeI(width, height);
        var info = new SKImageInfo(
            upright.Width, upright.Height, SKColorType.Rgba8888, SKAlphaType.Premul, colors);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.SetMatrix(origin.ToUprightMatrix(upright.Width, upright.Height));
        surface.Canvas.DrawImage(
            source,
            new SKRect(0, 0, width, height),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return surface.Snapshot();
    }
}
