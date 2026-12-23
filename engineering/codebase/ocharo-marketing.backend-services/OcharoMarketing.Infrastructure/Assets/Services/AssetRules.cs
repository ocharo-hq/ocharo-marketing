using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Domain.Assets.Entities;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Assets.Services;

/// <summary>The checks every stored asset passes, whichever store keeps its bytes.</summary>
internal static class AssetRules
{
    /// <summary>Returns the asset an upload becomes; refuses a wrong size, type, source, name, role or id.</summary>
    public static AssetModel Describe(
        byte[] bytes,
        string fileName,
        string provenance,
        string role,
        string? id,
        long maximumBytes)
    {
        if (bytes.Length == 0 || bytes.LongLength > maximumBytes)
            throw new AppException(
                MarketingErrors.TooLarge(
                    FormattableString.Invariant(
                        $"Choose a nonempty image smaller than {maximumBytes / 1_048_576d:0.#} MB.")));
        var contentType = DetectType(bytes)
            ?? throw new AppException(
                MarketingErrors.UnsupportedMedia("Only original PNG, JPEG and WebP images are accepted."));
        if (PixelRules.IsTooLarge(bytes))
            throw new AppException(
                MarketingErrors.TooLarge(
                    $"Choose an image of at most {PixelRules.MaximumMegapixels} megapixels."));
        if ((StorableText.FindRefusal(fileName) ?? StorableText.FindRefusal(provenance)) is { } refusal)
            throw new AppException(MarketingErrors.Invalid(refusal));
        var safeName = Path.GetFileName(fileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(safeName) || safeName.Length > 150) safeName = "image.png";
        if (provenance.Length > 4000 || string.IsNullOrWhiteSpace(provenance))
            throw new AppException(MarketingErrors.Invalid("Record the asset source before importing it."));
        if (role is not ("front" or "fabric" or "detail" or "reference" or "generated" or "card"))
            throw new AppException(MarketingErrors.Invalid("Choose a recognized image role."));
        id ??= Guid.NewGuid().ToString("N");
        if (id.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-'))
            throw new AppException(MarketingErrors.Invalid("Invalid asset identifier."));
        return new AssetModel(
            id,
            safeName,
            contentType,
            bytes.LongLength,
            Hash(bytes),
            provenance,
            $"/api/marketing/assets/{id}",
            role);
    }

    /// <summary>Returns a stored asset, or refuses other bytes under its immutable id.</summary>
    public static AssetModel Same(AssetRecord existing, string sha256)
    {
        var asset = MarketingJson.Read<AssetModel>(existing.Json);
        if (asset.Sha256 != sha256)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.OperationReused,
                    "This immutable asset identifier already contains different bytes."));
        return asset;
    }

    /// <summary>Finds an asset, or refuses an unknown id.</summary>
    public static async Task<AssetRecord> FindAsync(IAssetRepository repository, string id, CancellationToken ct) =>
        await repository.FindAssetAsync(id, ct) ?? throw new AppException(MarketingErrors.NotFound("Asset not found."));

    /// <summary>Returns the lowercase hex SHA-256 of the bytes.</summary>
    public static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The file extension WoD Files checks an image's type against.</summary>
    public static string Extension(string contentType) => contentType switch
    {
        "image/png" => "png",
        "image/jpeg" => "jpg",
        _ => "webp",
    };

    private static string? DetectType(byte[] bytes)
    {
        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return "image/png";
        if (bytes.Length >= 3 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255) return "image/jpeg";
        if (bytes.Length >= 12
            && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF"
            && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP")
            return "image/webp";
        return null;
    }
}
