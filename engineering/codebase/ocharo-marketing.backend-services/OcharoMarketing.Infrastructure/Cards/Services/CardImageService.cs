using System.Collections.Concurrent;
using System.Security.Cryptography;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Infrastructure.Assets.Extensions;
using OcharoMarketing.Infrastructure.Cards.Models;
using SkiaSharp;

namespace OcharoMarketing.Infrastructure.Cards.Services;

/// <summary>Provides images a card can embed, and where their garment sits.</summary>
internal sealed class CardImageService
{
    /// <summary>The largest image embedded as stored, in bytes; a larger one is embedded as a smaller copy.</summary>
    internal const int MaximumEmbeddedBytes = 5 * 1024 * 1024;

    /// <summary>The longest side of a smaller copy, twice the card's width.</summary>
    internal const int MaximumCopySide = 2160;

    private const int MaximumSide = 8192;
    private const long MaximumPixels = 20_000_000;
    private const int CopyQuality = 95;
    private const int VisibleAlpha = 4;
    private const int MaximumMeasured = 512;

    private readonly ConcurrentDictionary<string, GarmentBounds> measured = new(StringComparer.Ordinal);

    /// <summary>Checks an image and returns the one to embed: itself, or an upright copy that fits.</summary>
    /// <param name="image">The stored image.</param>
    /// <exception cref="CardCompositionException">The image cannot be drawn.</exception>
    internal CardImage Prepare(CardImage image)
    {
        if (FormatOf(image.ContentType) is not { } declared || image.Bytes.Length == 0)
            throw new CardCompositionException("Card images must be PNG, JPEG or WebP files.");

        // Inspect compressed image headers before allocating the full raster.
        using var data = SKData.CreateCopy(image.Bytes);
        using var codec = SKCodec.Create(data)
            ?? throw new CardCompositionException("The selected image cannot be decoded.");
        var info = codec.Info;
        if (info.Width is < 1 or > MaximumSide
            || info.Height is < 1 or > MaximumSide
            || (long)info.Width * info.Height > MaximumPixels)
            throw new CardCompositionException("The image exceeds the supported dimensions.");
        if (codec.EncodedFormat != declared)
            throw new CardCompositionException("The image content does not match its declared format.");

        return image.Bytes.Length > MaximumEmbeddedBytes || codec.EncodedOrigin != SKEncodedOrigin.TopLeft
            ? Copy(image, codec.EncodedOrigin)
            : image;
    }

    /// <summary>Finds the visible garment, reading each distinct image once.</summary>
    /// <param name="image">A prepared image.</param>
    /// <exception cref="CardCompositionException">The image has no visible garment.</exception>
    internal GarmentBounds Measure(CardImage image)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(image.Bytes));
        if (measured.TryGetValue(hash, out var known))
            return known;

        using var bitmap = Decode(image);
        var bounds = FindGarment(bitmap);
        if (measured.Count >= MaximumMeasured)
            measured.Clear();
        measured[hash] = bounds;

        return bounds;
    }

    private static GarmentBounds FindGarment(SKBitmap bitmap)
    {
        var pixels = bitmap.GetPixelSpan();
        var left = bitmap.Width;
        var right = -1;
        var top = -1;
        var bottom = -1;
        for (var y = 0; y < bitmap.Height; y++)
        {
            var row = pixels.Slice(y * bitmap.RowBytes, bitmap.Width * 4);
            var first = 0;
            while (first < bitmap.Width && row[first * 4 + 3] <= VisibleAlpha) first++;
            if (first == bitmap.Width) continue;

            var last = bitmap.Width - 1;
            while (row[last * 4 + 3] <= VisibleAlpha) last--;
            left = Math.Min(left, first);
            right = Math.Max(right, last);
            if (top < 0) top = y;
            bottom = y;
        }

        if (right < 0)
            throw new CardCompositionException("The hero image contains no visible garment.");

        return new GarmentBounds(bitmap.Width, bitmap.Height, left, top, right, bottom);
    }

    /// <summary>Redraws an image upright and no larger than a card needs; WebP keeps its transparency.</summary>
    private static CardImage Copy(CardImage image, SKEncodedOrigin origin)
    {
        using var source = Decode(image);
        var isTurned = origin.IsTurned();
        var width = isTurned ? source.Height : source.Width;
        var height = isTurned ? source.Width : source.Height;
        var scale = Math.Min(1f, (float)MaximumCopySide / Math.Max(width, height));

        using var copy = new SKBitmap(new SKImageInfo(
            Math.Max(1, (int)MathF.Round(width * scale)),
            Math.Max(1, (int)MathF.Round(height * scale)),
            SKColorType.Rgba8888,
            SKAlphaType.Premul));
        using (var canvas = new SKCanvas(copy))
        using (var drawn = SKImage.FromBitmap(source))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale);
            canvas.Concat(origin.ToUprightMatrix(width, height));
            canvas.DrawImage(drawn, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        using var result = SKImage.FromBitmap(copy);
        using var encoded = result.Encode(SKEncodedImageFormat.Webp, CopyQuality);
        return new CardImage(encoded.ToArray(), "image/webp");
    }

    private static SKBitmap Decode(CardImage image)
    {
        using var data = SKData.CreateCopy(image.Bytes);
        using var codec = SKCodec.Create(data);
        var bitmap = codec is null
            ? null
            : SKBitmap.Decode(
                codec,
                new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));

        return bitmap ?? throw new CardCompositionException("The selected image cannot be decoded.");
    }

    private static SKEncodedImageFormat? FormatOf(string contentType) => contentType switch
    {
        "image/png" => SKEncodedImageFormat.Png,
        "image/jpeg" => SKEncodedImageFormat.Jpeg,
        "image/webp" => SKEncodedImageFormat.Webp,
        _ => null,
    };
}
