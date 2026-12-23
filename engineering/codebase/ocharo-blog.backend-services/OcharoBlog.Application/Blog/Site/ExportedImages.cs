using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Collects the image copies an export's pages name, so the export carries exactly those.</summary>
internal sealed class ExportedImages
{
    private readonly Dictionary<string, ExportedImage> files = new(StringComparer.Ordinal);

    /// <summary>Gets each copy by the name of its entry.</summary>
    public IReadOnlyDictionary<string, ExportedImage> Files => files;

    /// <summary>Gets the SHA-256 of every image a page names.</summary>
    public IReadOnlyCollection<string> Sha256s => files.Values.Select(file => file.Sha256).Distinct().ToList();

    /// <summary>Names an image's copy at a width in the export, and keeps it for the archive.</summary>
    /// <param name="sha256">The image's SHA-256.</param>
    /// <param name="width">The copy's width.</param>
    public string Address(string sha256, int width)
    {
        var name = width == MediaPreview.WidestWidth ? $"media/{sha256}.webp" : $"media/{sha256}-{width}.webp";
        files[name] = new ExportedImage(sha256, width);
        return "/" + name;
    }
}
