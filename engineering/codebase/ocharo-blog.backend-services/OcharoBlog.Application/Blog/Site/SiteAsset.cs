using System.Security.Cryptography;
using System.Text;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents a stylesheet or script whose address changes with its text, so browsers may keep it.</summary>
/// <param name="text">The asset's text.</param>
/// <param name="contentType">The media type of the text.</param>
internal sealed class SiteAsset(string text, string contentType)
{
    /// <summary>Gets the asset's text.</summary>
    public string Text { get; } = text;

    /// <summary>Gets the start of the text's SHA-256.</summary>
    public string Version { get; } = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];

    /// <summary>Reads an asset embedded in this assembly.</summary>
    /// <param name="name">The resource's logical name.</param>
    /// <param name="contentType">The media type of the text.</param>
    public static SiteAsset Read(string name, string contentType)
    {
        using var stream = typeof(SiteAsset).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded asset {name} is missing.");
        using var reader = new StreamReader(stream);
        return new SiteAsset(reader.ReadToEnd(), contentType);
    }

    /// <summary>Names the asset at a path in its current version.</summary>
    /// <param name="path">The path the asset is served at.</param>
    public string At(string path)
    {
        return $"{path}?v={Version}";
    }

    /// <summary>Creates the answer a path of the asset gets.</summary>
    public SitePage ToPage()
    {
        return new SitePage(Text, contentType, Version: Version);
    }
}
