using AwesomeAssertions;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Tests.Support.Assets;
using SkiaSharp;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Assets;

/// <summary>The small WebP a list shows instead of an original.</summary>
public sealed class AssetPreviewsTests
{
    [Theory]
    [InlineData(1600, 2000, 512, 640)]
    [InlineData(300, 200, 300, 200)]
    public void Make_ShouldKeepTheShapeWithin640Pixels(int width, int height, int previewWidth, int previewHeight)
    {
        var preview = AssetPreviews.Make(Picture(width, height, SKEncodedImageFormat.Png));

        using var codec = SKCodec.Create(SKData.CreateCopy(preview));
        codec.EncodedFormat.Should().Be(SKEncodedImageFormat.Webp);
        (codec.Info.Width, codec.Info.Height).Should().Be((previewWidth, previewHeight));
    }

    [Fact]
    public void Make_ShouldTurnThePictureUpright_WhenACameraMarkedItTurned()
    {
        // The left half is red. Orientation 6 asks for a quarter turn clockwise, which puts red on top.
        var preview = AssetPreviews.Make(Marked(Picture(1600, 800, SKEncodedImageFormat.Jpeg), 6));

        using var bitmap = SKBitmap.Decode(preview);
        (bitmap.Width, bitmap.Height).Should().Be((320, 640));
        bitmap.GetPixel(160, 60).Red.Should().BeGreaterThan(200);
        bitmap.GetPixel(160, 580).Red.Should().BeLessThan(60);
    }

    [Fact]
    public void Make_ShouldReturnNothing_WhenTheBytesAreNoPicture()
    {
        AssetPreviews.Make([137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3]).Should().BeNull();
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void Make_ShouldReturnNothing_WhenTheHeaderNamesTooManyPixels(SKEncodedImageFormat format)
    {
        // A JPEG decodes to an eighth of its size, so its own pixels count and not the smaller copy's.
        AssetPreviews.Make(ClaimedPicture.Of(format, 8000, 5001)).Should().BeNull();
    }

    /// <summary>A picture whose left half is red and right half blue.</summary>
    private static byte[] Picture(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Blue);
        using var paint = new SKPaint { Color = SKColors.Red };
        canvas.DrawRect(0, 0, width / 2f, height, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 95);
        return data.ToArray();
    }

    /// <summary>Puts an EXIF orientation right after a JPEG's first marker.</summary>
    private static byte[] Marked(byte[] jpeg, byte orientation)
    {
        byte[] exif =
        [
            0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0,
            1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0,
            0, 0, 0, 0,
        ];
        return [.. jpeg[..2], .. exif, .. jpeg[2..]];
    }
}
