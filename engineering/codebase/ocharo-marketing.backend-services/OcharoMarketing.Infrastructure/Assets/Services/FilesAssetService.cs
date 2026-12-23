using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Domain.Assets.Entities;
using OcharoMarketing.Infrastructure.Core;
using WoD.Sdk.Beta.Be.Files;
using WoD.Sdk.Beta.Be.Files.References;
using WoD.Sdk.Beta.Be.Files.Store;
using WoD.Sdk.Beta.Be.Files.Uploads;
using WoD.Sdk.Beta.Be.Files.Urls;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoMarketing.Infrastructure.Assets.Services;

/// <summary>Stores assets and export ZIPs in WoD Files, once per SHA-256; earlier ones read from local blobs.</summary>
/// <remarks>A person's request calls Files with their exchanged token, any other call with Marketing's own.</remarks>
public sealed class FilesAssetService(
    IAssetRepository repository,
    IPostRepository posts,
    IFileUploadsBroker uploads,
    IFileReferencesBroker references,
    IFileUrlsBroker urls,
    IFileStoreBroker store,
    LocalAssetService local,
    IOptions<MarketingOptions> options,
    TimeProvider time) : IAssetService
{
    /// <summary>How long one file may take to read, its last byte included.</summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromMinutes(1);

    public async Task<PrivateAssetContent> ReadAsync(string id, CancellationToken ct)
    {
        var record = await AssetRules.FindAsync(repository, id, ct);
        if (FileOf(record.FileId) is not { } file) return await local.ReadLocalAsync(record, ct);
        var asset = MarketingJson.Read<AssetModel>(record.Json);
        return new(
            asset,
            await ReadFileAsync(
                file,
                asset.Sha256,
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ImageUnavailable,
                    "Asset integrity failed. Restore the original before exporting."),
                ct));
    }

    public async Task<AssetContent> OpenAsync(string id, CancellationToken ct)
    {
        var record = await AssetRules.FindAsync(repository, id, ct);
        if (FileOf(record.FileId) is not { } file)
        {
            var content = await local.ReadLocalAsync(record, ct);
            return new(content.Asset, null, content.Bytes);
        }

        var link = Unwrap(
            await urls.IssueAsync(
                file,
                new UrlSpec { Lifetime = AssetContent.LinkLifetime, Disposition = FileDisposition.Inline },
                ct));
        return new(MarketingJson.Read<AssetModel>(record.Json), link.Url, null);
    }

    public async Task<AssetModel> SaveAsync(
        byte[] bytes,
        string fileName,
        string provenance,
        string role,
        CancellationToken ct,
        string? id = null)
    {
        var asset = AssetRules.Describe(bytes, fileName, provenance, role, id, options.Value.MaximumAssetBytes);
        var existing = await repository.FindAssetAsync(asset.Id, ct);
        if (existing is not null)
        {
            var stored = AssetRules.Same(existing, asset.Sha256);
            if (existing.FileId is null)
                await repository.SetAssetFileAsync(
                    existing.Id,
                    (
                        await UploadAsync(
                            bytes,
                            ImageName(asset),
                            asset.ContentType,
                            MarketingFiles.AssetReference,
                            asset.Sha256,
                            ct)).ToString(),
                    ct);
            return stored;
        }

        var file = await UploadAsync(
            bytes,
            ImageName(asset),
            asset.ContentType,
            MarketingFiles.AssetReference,
            asset.Sha256,
            ct);
        // A parallel save of the same id may have won; its record answers, or refuses other bytes.
        return AssetRules.Same(
            await repository.SaveAssetAsync(asset, string.Empty, ct, file.ToString()),
            asset.Sha256);
    }

    public async Task<byte[]> ExportDraftAsync(string id, CancellationToken ct)
    {
        var draft = await DraftExports.ApprovedAsync(posts, id, ct);
        if (await repository.FindExportFileAsync(draft.Id, draft.Revision, ct) is { } recorded)
            return await ReadExportAsync(recorded, ct);
        if (await local.ReadExportAsync(draft, ct) is { } before) return before;

        var bytes = await DraftExports.BuildAsync(draft, assetId => ReadAsync(assetId, ct));
        var sha = AssetRules.Hash(bytes);
        var file = await UploadAsync(
            bytes,
            $"ocharo-draft-{draft.Id}-{draft.Revision}.zip",
            "application/zip",
            MarketingFiles.ExportReference,
            sha,
            ct);
        var first = await repository.SaveExportFileAsync(
            new ExportFileRecord
            {
                DraftId = draft.Id,
                Revision = draft.Revision,
                Sha256 = sha,
                FileId = file.ToString()
            },
            ct);
        return first.Sha256 == sha ? bytes : await ReadExportAsync(first, ct);
    }

    /// <summary>Returns a Files call's value, or refuses the request with the status its failure maps to.</summary>
    internal static T Unwrap<T>(Result<T> result) where T : notnull =>
        result.Match(value => value, error => throw Refusal(error));

    private static void Unwrap(Result result) => result.Match(() => true, error => throw Refusal(error));

    private static AppException Refusal(AppError error) => error.Type switch
    {
        AppErrorType.Validation => new AppException(MarketingErrors.Invalid(error.Message)),
        AppErrorType.NotFound => new AppException(MarketingErrors.NotFound("The file is gone from WoD Files.")),
        AppErrorType.ExternalUnavailable =>
            Unreachable(),
        _ => new AppException(MarketingErrors.Refused($"WoD Files refused the call: {error.Message}")),
    };

    private static AppException Unreachable() =>
        new(MarketingErrors.Unavailable("WoD Files is unavailable; try again shortly."));

    /// <summary>Parses a recorded file id; none for a record made before Files.</summary>
    private static FileId? FileOf(string? value) => value is not null && FileId.TryParse(value, out var id) ? id : null;

    /// <summary>Names an asset's file in Files: its hash and the extension Files checks against its bytes.</summary>
    private static string ImageName(AssetModel asset) =>
        $"{asset.Sha256[..16]}.{AssetRules.Extension(asset.ContentType)}";

    /// <summary>Uploads bytes once per SHA-256 and attaches the reference that keeps them alive.</summary>
    private async Task<FileId> UploadAsync(
        byte[] bytes,
        string name,
        string contentType,
        string reference,
        string sha,
        CancellationToken ct)
    {
        FileModel file;
        await using (var content = new MemoryStream(bytes, false))
        {
            var spec = new UploadSpec
            {
                Name = name,
                ContentType = contentType,
                AppId = MarketingFiles.AppId,
                IdempotencyKey = $"{reference}:{sha}",
            };
            file = Unwrap(await uploads.UploadAsync(content, spec, ct));
        }
        Unwrap(await references.AttachAsync(file.Id, new FileReference(reference, sha), ct));
        return file.Id;
    }

    private async Task<byte[]> ReadExportAsync(ExportFileRecord recorded, CancellationToken ct) =>
        FileOf(recorded.FileId) is { } file
            ? await ReadFileAsync(
                file,
                recorded.Sha256,
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ExportUnavailable,
                    "The stored export failed its integrity check. Approve the draft again to export it anew."),
                ct)
            : throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.ExportUnavailable,
                "The stored export is unavailable."));

    /// <summary>Reads a file's bytes from Files, checked against the SHA-256 Marketing recorded.</summary>
    private async Task<byte[]> ReadFileAsync(FileId file, string sha256, AppError damaged, CancellationToken ct)
    {
        // The Files client's own timeout ends with the headers; a body that stalls must end the read too.
        using var timeout = new CancellationTokenSource(ReadTimeout, time);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        using var buffer = new MemoryStream();
        try
        {
            var content = Unwrap(await store.OpenReadAsync(file, null, deadline.Token));
            await using var stream = content.Content;
            await stream.CopyToAsync(buffer, deadline.Token);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested
            && exception is OperationCanceledException or HttpRequestException or IOException)
        {
            throw Unreachable();
        }

        var bytes = buffer.ToArray();
        if (AssetRules.Hash(bytes) != sha256) throw new AppException(damaged);
        return bytes;
    }
}
