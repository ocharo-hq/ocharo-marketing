using System.Buffers.Binary;
using SkiaSharp;

namespace OcharoMarketing.Tests.Support.Assets;

/// <summary>Makes small picture files whose headers claim another size, as a decompression bomb does.</summary>
public static class ClaimedPicture
{
    /// <summary>Returns a 64 by 64 picture whose header names the given size.</summary>
    /// <param name="format">PNG, JPEG or WebP.</param>
    /// <param name="width">The width to claim.</param>
    /// <param name="height">The height to claim.</param>
    public static byte[] Of(SKEncodedImageFormat format, int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(64, 64, SKColorType.Rgba8888, SKAlphaType.Opaque));
        bitmap.Erase(SKColors.Brown);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 80);
        var bytes = data.ToArray();
        switch (format)
        {
            case SKEncodedImageFormat.Png:
                BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
                BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
                BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(29), Crc(bytes.AsSpan(12, 17)));
                break;
            case SKEncodedImageFormat.Jpeg:
                var frame = bytes.AsSpan().IndexOf([(byte)0xFF, (byte)0xC0]);
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(frame + 5), (ushort)height);
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(frame + 7), (ushort)width);
                break;
            default:
                var start = bytes.AsSpan().IndexOf([(byte)0x9D, (byte)0x01, (byte)0x2A]);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(start + 3), (ushort)width);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(start + 5), (ushort)height);
                break;
        }

        return bytes;
    }

    /// <summary>The checksum a PNG chunk ends with.</summary>
    private static uint Crc(ReadOnlySpan<byte> chunk)
    {
        var crc = uint.MaxValue;
        foreach (var value in chunk)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc & 1) == 1 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }

        return ~crc;
    }
}
