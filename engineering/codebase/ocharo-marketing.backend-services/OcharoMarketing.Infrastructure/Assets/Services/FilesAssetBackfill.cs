using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Domain.Assets.Entities;
using WoD.Sdk.Beta.Be.Files;
using WoD.Sdk.Beta.Be.Files.References;
using WoD.Sdk.Beta.Be.Files.Store;
using WoD.Sdk.Beta.Be.Files.Uploads;
using WoD.Sdk.Beta.Be.Files.Urls;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoMarketing.Infrastructure.Assets.Services;

/// <summary>Fills the file id of each asset and export made before Files, matched by SHA-256.</summary>
public sealed partial class FilesAssetBackfill(
    IAssetRepository repository,
    IBlobRepository blobs,
    IFileStoreBroker files,
    ILogger<FilesAssetBackfill> logger)
{
    public async Task RunAsync(CancellationToken ct)
    {
        var assets = (await repository.GetAssetsWithoutFileAsync(ct))
            .GroupBy(record => MarketingJson.Read<AssetModel>(record.Json).Sha256, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(record => record.Id).ToArray(),
                StringComparer.Ordinal);
        var exports = await LocalExportsWithoutFileAsync(ct);
        if (assets.Count == 0 && exports.Count == 0) return;

        var filled = 0;
        string? cursor = null;
        do
        {
            var page = await files.ListAsync(
                new FileQuery { AppId = MarketingFiles.AppId, Cursor = cursor, Limit = FilesConstants.MaxPageSize },
                ct);
            if (page is Result<FilePage>.Failure failure)
            {
                LogFilesRefused(failure.Error.Type, failure.Error.Message);
                return;
            }
            var (items, next) = page is Result<FilePage>.Success success
                ? (success.Value.Items, success.Value.NextCursor)
                : ([], null);
            foreach (var file in items)
            {
                if (assets.Remove(file.Sha256, out var ids))
                    foreach (var id in ids)
                    {
                        await repository.SetAssetFileAsync(id, file.Id.ToString(), ct);
                        filled++;
                    }
                if (exports.Remove(file.Sha256, out var revisions))
                    foreach (var (draftId, revision) in revisions)
                    {
                        await repository.SaveExportFileAsync(
                            new ExportFileRecord
                            {
                                DraftId = draftId,
                                Revision = revision,
                                Sha256 = file.Sha256,
                                FileId = file.Id.ToString()
                            },
                            ct);
                        filled++;
                    }
            }
            cursor = next;
        }
        while (cursor is not null && (assets.Count > 0 || exports.Count > 0));

        if (filled > 0 || assets.Count > 0 || exports.Count > 0)
            LogFileIdsFilled(filled, assets.Count, exports.Count);
    }

    /// <summary>Hashes the local export ZIPs no export file records yet, by SHA-256.</summary>
    private async Task<Dictionary<string, List<(string DraftId, int Revision)>>> LocalExportsWithoutFileAsync(
        CancellationToken ct)
    {
        var waiting = new Dictionary<string, List<(string DraftId, int Revision)>>(StringComparer.Ordinal);
        await foreach (var blob in blobs.ListAsync(DraftExports.LocalPrefix, ct))
        {
            if (blob is null || !DraftExports.TryParseLocalPath(blob.Path, out var draftId, out var revision)
                || await repository.FindExportFileAsync(draftId, revision, ct) is not null)
                continue;
            await using var stream = await blobs.OpenReadAsync(blob.Path, ct);
            if (stream is null) continue;
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            var sha = AssetRules.Hash(buffer.ToArray());
            if (!waiting.TryGetValue(sha, out var revisions)) waiting[sha] = revisions = [];
            revisions.Add((draftId, revision));
        }
        return waiting;
    }

    [LoggerMessage(EventId = 2603, Level = LogLevel.Warning,
        Message = "Marketing's file ids stay unfilled: WoD Files answered {ErrorType}: {Reason}")]
    private partial void LogFilesRefused(AppErrorType errorType, string reason);

    [LoggerMessage(EventId = 2604, Level = LogLevel.Information,
        Message = "Marketing filled {FilledCount} file ids from WoD Files; {AssetCount} asset hashes and {ExportCount} "
            + "export hashes still read from the local blob folder")]
    private partial void LogFileIdsFilled(int filledCount, int assetCount, int exportCount);
}
