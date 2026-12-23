using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Assets.Services;

/// <summary>Builds an approved revision's export ZIP, and names the local blob of an earlier one.</summary>
internal static class DraftExports
{
    private const string LocalFolder = "exports";

    /// <summary>Finds a draft whose current revision is approved, or refuses the export.</summary>
    public static async Task<DraftModel> ApprovedAsync(IPostRepository repository, string id, CancellationToken ct)
    {
        var draft = await repository.FindDraftAsync(id, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Draft not found."));
        if (draft.ApprovedRevision != draft.Revision)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.DraftNotApproved,
                    "Approve the current draft with selected media before exporting."));
        return draft;
    }

    /// <summary>The local blob of a revision's export: <c>exports/{draft}/{revision}.zip</c>.</summary>
    public static string LocalPath(string draftId, int revision) =>
        $"{LocalFolder}/{draftId}/{revision.ToString(CultureInfo.InvariantCulture)}.zip";

    /// <summary>The prefix every local export blob starts with.</summary>
    public static string LocalPrefix => $"{LocalFolder}/";

    /// <summary>The prefix the local export blobs of one draft start with.</summary>
    public static string LocalPrefixOf(string draftId) => $"{LocalPrefix}{draftId}/";

    /// <summary>Reads the draft and revision a local export blob belongs to; false for any other blob.</summary>
    public static bool TryParseLocalPath(string path, out string draftId, out int revision)
    {
        var parts = path.Split('/');
        draftId = parts.Length == 3 ? parts[1] : string.Empty;
        revision = 0;
        return parts.Length == 3
            && parts[0] == LocalFolder
            && draftId.Length > 0
            && parts[2].EndsWith(".zip", StringComparison.Ordinal)
            && int.TryParse(parts[2][..^4], NumberStyles.None, CultureInfo.InvariantCulture, out revision);
    }

    /// <summary>Builds the ZIP: the caption, a manifest, and each selected asset's checked bytes.</summary>
    public static async Task<byte[]> BuildAsync(DraftModel draft, Func<string, Task<PrivateAssetContent>> read)
    {
        var assets = new List<PrivateAssetContent>();
        foreach (var assetId in draft.MediaIds) assets.Add(await read(assetId));
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            AddEntry(archive, "caption.txt", Encoding.UTF8.GetBytes(draft.Caption), draft.UpdatedAt);
            AddEntry(archive, "manifest.json", Encoding.UTF8.GetBytes(MarketingJson.Write(new {
                schemaVersion = 1, draft, assets = assets.Select(x => x.Asset).ToArray(),
                publication = "manual-export-only", exportedRevision = draft.Revision })), draft.UpdatedAt);
            for (var index = 0; index < assets.Count; index++)
                AddEntry(
                    archive,
                    $"media/{index + 1:00}-{assets[index].Asset.FileName}",
                    assets[index].Bytes,
                    draft.UpdatedAt);
        }
        return buffer.ToArray();
    }

    private static void AddEntry(ZipArchive archive, string name, byte[] bytes, DateTimeOffset timestamp)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = timestamp.Year >= 1980
            ? timestamp
            : new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var stream = entry.Open();
        stream.Write(bytes);
    }
}
