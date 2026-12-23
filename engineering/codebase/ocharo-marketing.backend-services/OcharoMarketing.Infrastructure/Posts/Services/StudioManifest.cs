using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OcharoMarketing.Infrastructure.Posts.Services;

/// <summary>Represents what a checked Studio review manifest says about its image.</summary>
internal sealed record StudioManifest
{
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>Gets the export's id, which the imported draft takes.</summary>
    public required string ExportId { get; init; }

    /// <summary>Gets the look the image shows.</summary>
    public required string LookId { get; init; }

    /// <summary>Gets the look's name; none for an unnamed one.</summary>
    public string? DesignName { get; init; }

    /// <summary>Gets the image's file name.</summary>
    public required string FileName { get; init; }

    /// <summary>Gets the whole manifest.</summary>
    public required JsonElement Document { get; init; }

    /// <summary>Reads a manifest; none for one that is malformed or does not describe the image.</summary>
    /// <param name="manifest">The manifest's bytes.</param>
    /// <param name="image">The image's bytes.</param>
    public static StudioManifest? TryRead(byte[] manifest, byte[] image)
    {
        try
        {
            using var document = JsonDocument.Parse(manifest);
            return Read(document.RootElement.Clone(), image);
        }
        catch (Exception exception)
            when (exception is JsonException
                or InvalidOperationException
                or KeyNotFoundException
                or FormatException)
        {
            return null;
        }
    }

    private static StudioManifest Read(JsonElement data, byte[] image)
    {
        RequireStorable(data);
        var source = data.GetProperty("source");
        var derivative = data.GetProperty("derivative");
        var design = data.GetProperty("design");
        Require(data.GetProperty("schemaVersion").GetInt32() == 1);
        Require(source.GetProperty("application").GetString() == "ocharo-studio");
        Require(source.GetProperty("revision").GetInt32() >= 0);
        Require(data.GetProperty("sourceApproval").GetProperty("status").GetString() == "approved-for-review");
        Require(derivative.GetProperty("classification").GetString() == "creative-visualization");
        Require(derivative.GetProperty("mediaType").GetString() == "image/png");
        Require(derivative.GetProperty("bytes").GetInt64() == image.Length);
        Require(derivative.GetProperty("sha256").GetString() == Hash(image));
        Require(image.AsSpan().StartsWith(PngSignature));
        var document = design.GetProperty("document");
        Require(design.GetProperty("sha256").GetString() == Hash(Encoding.UTF8.GetBytes(StudioJson.Write(document))));
        foreach (var release in data.GetProperty("assetReleases").EnumerateArray())
            Require(IsHash(release.GetProperty("sha256").GetString()));
        foreach (var material in data.GetProperty("materials").EnumerateArray())
            Require(IsHash(material.GetProperty("sha256").GetString()));
        return new StudioManifest
        {
            ExportId = Guid.Parse(data.GetProperty("exportId").GetString() ?? "").ToString("N"),
            LookId = RequireText(source.GetProperty("lookId")),
            DesignName = document.TryGetProperty("name", out var name) ? name.GetString() : null,
            FileName = RequireText(derivative.GetProperty("fileName")),
            Document = data,
        };
    }

    /// <summary>Returns the lowercase hex SHA-256 of the bytes.</summary>
    public static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Refuses text the store cannot hold: a NUL, or half of a surrogate pair.</summary>
    private static void RequireStorable(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in value.EnumerateObject())
                {
                    Require(!property.Name.Contains('\0'));
                    RequireStorable(property.Value);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray())
                    RequireStorable(item);
                break;
            case JsonValueKind.String:
                // Reading a lone surrogate throws, which refuses the manifest.
                Require(!value.GetString()!.Contains('\0'));
                break;
        }
    }

    private static string RequireText(JsonElement value)
    {
        var text = value.GetString();
        Require(!string.IsNullOrWhiteSpace(text));
        return text!;
    }

    private static bool IsHash(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    private static void Require(bool isValid)
    {
        if (!isValid) throw new FormatException();
    }
}
