using AwesomeAssertions;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Infrastructure.Cards.Models;
using OcharoMarketing.Infrastructure.Cards.Services;
using OcharoMarketing.Tests.Support;
using SkiaSharp;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Cards;

/// <summary>What a card accepts as an image, what it embeds, and where it finds the garment.</summary>
public sealed class CardImageServiceTests
{
    private readonly CardImageService service = new();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Measure_ShouldMatchAPixelByPixelRead(int seed)
    {
        using var bitmap = Scattered(97, 61, seed);
        var image = Encoded(bitmap, SKEncodedImageFormat.Png);

        service.Measure(image).Should().Be(PixelByPixel(bitmap));
    }

    [Fact]
    public void Measure_ShouldReadAnImageOnce()
    {
        var first = service.Measure(CardFixtures.Image(true));

        service.Measure(CardFixtures.Image(true)).Should().BeSameAs(first);
        first.Should().Be(new GarmentBounds(120, 200, 35, 12, 84, 191));
    }

    [Fact]
    public void Compose_ShouldEmbedAWebPHero()
    {
        using var bitmap = Garment(400, 600);
        var hero = Encoded(bitmap, SKEncodedImageFormat.Webp);
        var cards = new HtmlCardRenderingService(new UnusedRenderingBroker());

        var html = cards.Compose(CardFixtures.Input("Nimcha") with { HeroImage = hero }).Html;

        html.Should().Contain($"src=\"data:image/webp;base64,{Convert.ToBase64String(hero.Bytes)}\"");
    }

    [Fact]
    public void Prepare_ShouldEmbedASmallerCopyWithTheSameGarment_WhenTheImageIsLarge()
    {
        using var bitmap = Noisy(3000, 2400);
        var image = Encoded(bitmap, SKEncodedImageFormat.Png);
        image.Bytes.Length.Should().BeGreaterThan(CardImageService.MaximumEmbeddedBytes);

        var prepared = service.Prepare(image);

        prepared.ContentType.Should().Be("image/webp");
        prepared.Bytes.Length.Should().BeLessThan(CardImageService.MaximumEmbeddedBytes);
        var stored = service.Measure(image);
        var copy = service.Measure(prepared);
        copy.ImageWidth.Should().Be(CardImageService.MaximumCopySide);
        var scale = (double)CardImageService.MaximumCopySide / stored.ImageWidth;
        copy.ImageHeight.Should().BeCloseTo((int)(stored.ImageHeight * scale), 1);
        copy.Left.Should().BeCloseTo((int)(stored.Left * scale), 2);
        copy.Top.Should().BeCloseTo((int)(stored.Top * scale), 2);
        copy.Right.Should().BeCloseTo((int)(stored.Right * scale), 2);
        copy.Bottom.Should().BeCloseTo((int)(stored.Bottom * scale), 2);
    }

    [Theory]
    [InlineData(1, 40, 20)]
    [InlineData(3, 40, 20)]
    [InlineData(6, 20, 40)]
    [InlineData(8, 20, 40)]
    public void Prepare_ShouldTurnAPhotoUpright_WhenTheCameraRecordedItTurned(int origin, int width, int height)
    {
        // Upright, the photo is red on top: each stored form below turns that way through its Exif orientation.
        var photo = Photo(origin, width, height);

        var prepared = service.Prepare(photo);

        using var upright = SKBitmap.Decode(prepared.Bytes);
        (upright.Width, upright.Height).Should().Be((40, 20));
        IsRed(upright.GetPixel(20, 3)).Should().BeTrue();
        IsRed(upright.GetPixel(20, 16)).Should().BeFalse();
    }

    [Fact]
    public void Prepare_ShouldRefuseAnotherFormat()
    {
        FluentActions.Invoking(() => service.Prepare(new CardImage([1, 2, 3], "image/gif")))
            .Should().ThrowExactly<CardCompositionException>().WithMessage("*PNG, JPEG or WebP*");
    }

    private static bool IsRed(SKColor color) => color.Red > 150 && color.Blue < 100;

    /// <summary>Stores a 40 by 20 photo, red above blue, the way a camera held at that orientation does.</summary>
    private static CardImage Photo(int origin, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Blue);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(
                origin switch
                {
                    1 => new SKRect(0, 0, width, 10),
                    3 => new SKRect(0, 10, width, height),
                    6 => new SKRect(0, 0, 10, height),
                    _ => new SKRect(10, 0, width, height),
                },
                red);
        }
        var jpeg = Encoded(bitmap, SKEncodedImageFormat.Jpeg).Bytes;
        // An APP1 segment with one Exif tag, 0x0112 Orientation, right after the start marker.
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)origin, 0, 0,
            0, 0, 0, 0,
        ];
        return new CardImage([.. jpeg[..2], .. exif, .. jpeg[2..]], "image/jpeg");
    }

    private static GarmentBounds PixelByPixel(SKBitmap bitmap)
    {
        var (left, top, right, bottom) = (bitmap.Width, bitmap.Height, -1, -1);
        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            if (bitmap.GetPixel(x, y).Alpha <= 4) continue;
            (left, top) = (Math.Min(left, x), Math.Min(top, y));
            (right, bottom) = (Math.Max(right, x), Math.Max(bottom, y));
        }

        return new GarmentBounds(bitmap.Width, bitmap.Height, left, top, right, bottom);
    }

    private static SKBitmap Scattered(int width, int height, int seed)
    {
        var random = new Random(seed);
        var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Transparent);
        for (var i = 0; i < 12; i++)
            bitmap.SetPixel(
                random.Next(10, width - 10),
                random.Next(5, height - 5),
                new SKColor(200, 80, 90, (byte)random.Next(1, 256)));

        return bitmap;
    }

    private static SKBitmap Garment(int width, int height)
    {
        var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Transparent);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = new SKColor(95, 70, 73) };
        canvas.DrawRect(width / 4f, height / 10f, width / 2f, height * 0.8f, paint);

        return bitmap;
    }

    private static SKBitmap Noisy(int width, int height)
    {
        var random = new Random(7);
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var pixels = new byte[width * height * 4];
        for (var y = 300; y < height - 300; y++)
        for (var x = 600; x < width - 600; x++)
        {
            var at = (y * width + x) * 4;
            pixels[at] = (byte)random.Next(256);
            pixels[at + 1] = (byte)random.Next(256);
            pixels[at + 2] = (byte)random.Next(256);
            pixels[at + 3] = 255;
        }
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);

        return bitmap;
    }

    private static CardImage Encoded(SKBitmap bitmap, SKEncodedImageFormat format)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 100);
        return new CardImage(data.ToArray(), format switch
        {
            SKEncodedImageFormat.Png => "image/png",
            SKEncodedImageFormat.Jpeg => "image/jpeg",
            _ => "image/webp",
        });
    }
}
