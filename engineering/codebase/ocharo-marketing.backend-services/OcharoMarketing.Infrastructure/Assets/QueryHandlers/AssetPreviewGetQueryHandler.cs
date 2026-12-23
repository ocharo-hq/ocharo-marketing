using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Queries;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Infrastructure.Assets.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoMarketing.Infrastructure.Assets.QueryHandlers;

/// <summary>Handles <see cref="AssetPreviewGetQuery"/>.</summary>
internal sealed class AssetPreviewGetQueryHandler(
    IAssetRepository repository,
    IAssetService assets,
    IBlobRepository blobs)
    : IQueryHandler<AssetPreviewGetQuery, AppResult<AssetPreviewModel>>
{
    /// <summary>Lets one preview be made at a time: a page asks for dozens, each worth megabytes.</summary>
    private static readonly SemaphoreSlim Making = new(1, 1);

    /// <inheritdoc />
    public async ValueTask<AppResult<AssetPreviewModel>> HandleAsync(AssetPreviewGetQuery request, CancellationToken ct)
    {
        var record = await AssetRules.FindAsync(repository, request.Id, ct);
        var path = AssetPreviews.PathOf(MarketingJson.Read<AssetModel>(record.Json).Sha256);
        var preview = await ReadAsync(path, ct) ?? await MakeAsync(request.Id, path, ct);

        return preview is null
            ? AppResult<AssetPreviewModel>.Fail(
                MarketingErrors.Unprocessable("This image has no preview. Open the original."))
            : AppResult<AssetPreviewModel>.Ok(
                new AssetPreviewModel { Bytes = preview, ContentType = AssetPreviews.ContentType });
    }

    private async Task<byte[]?> MakeAsync(string id, string path, CancellationToken ct)
    {
        await Making.WaitAsync(ct);
        try
        {
            // The request before this one may have made it; only then is the original worth its memory.
            if (await ReadAsync(path, ct) is { } made) return made;
            var original = await assets.ReadAsync(id, ct);
            if (AssetPreviews.Make(original.Bytes) is not { } preview) return null;
            using var content = new MemoryStream(preview, false);
            await blobs.SaveAsync(path, content, AssetPreviews.ContentType, ct);
            return preview;
        }
        finally
        {
            Making.Release();
        }
    }

    private async Task<byte[]?> ReadAsync(string path, CancellationToken ct)
    {
        await using var stored = await blobs.OpenReadAsync(path, ct);
        if (stored is null) return null;
        using var buffer = new MemoryStream();
        await stored.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }
}
