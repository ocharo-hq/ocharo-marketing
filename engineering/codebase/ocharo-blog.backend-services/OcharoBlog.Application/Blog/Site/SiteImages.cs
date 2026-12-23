using System.Globalization;
using System.Net;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Renders a page's stored images in the widths a screen needs, each at its own proportions.</summary>
/// <param name="records">The images the page may show, by SHA-256; one that is absent renders without its size.</param>
/// <param name="address">Names an image's copy at a width.</param>
public sealed class SiteImages(
    IReadOnlyDictionary<string, MediaBlobRecord> records,
    Func<string, int, string> address)
{
    /// <summary>Names an image's widest copy.</summary>
    /// <param name="sha256">The image's SHA-256.</param>
    public string Url(string sha256)
    {
        return address(sha256, MediaPreview.WidestWidth);
    }

    /// <summary>Names an image's narrowest copy, for a mark that is never shown large.</summary>
    /// <param name="sha256">The image's SHA-256.</param>
    public string SmallUrl(string sha256)
    {
        return address(sha256, MediaPreview.Widths[0]);
    }

    /// <summary>Renders an image element.</summary>
    /// <param name="sha256">The image's SHA-256.</param>
    /// <param name="alt">What the image shows.</param>
    /// <param name="slotWidth">The widest the page lays the image out, in CSS pixels.</param>
    /// <param name="attributes">Further attributes, such as <c>loading="lazy"</c>.</param>
    public string Tag(string sha256, string? alt, int slotWidth, string attributes)
    {
        var size = records.GetValueOrDefault(sha256) is { Width: { } width, Height: { } height }
            ? Sources(sha256, width, slotWidth) + string.Create(
                CultureInfo.InvariantCulture,
                $" width=\"{width}\" height=\"{height}\"")
            : "";
        return $"<img src=\"{E(Url(sha256))}\" alt=\"{E(alt)}\"{size} {attributes}>";
    }

    /// <summary>Lists the copies narrower than the image beside its widest; none when no copy is narrower.</summary>
    private string Sources(string sha256, int width, int slotWidth)
    {
        var narrower = MediaPreview.Widths.Where(w => w < width && w < MediaPreview.WidestWidth).ToList();
        if (narrower.Count == 0) return "";

        var widest = Math.Min(width, MediaPreview.WidestWidth);
        var sources = narrower.Select(w => $"{address(sha256, w)} {w}w").Append($"{Url(sha256)} {widest}w");
        return $" srcset=\"{E(string.Join(", ", sources))}\" sizes=\"min(100vw, {Math.Min(slotWidth, width)}px)\"";
    }

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");
}
