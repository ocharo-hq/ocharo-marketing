using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Assets.Entities;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Models;
using OcharoMarketing.Infrastructure.Automation.Mappers;
using OcharoMarketing.Infrastructure.Core;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoMarketing.Infrastructure.Automation.Services;

/// <summary>Provides the copy of Ocharo Catalogue's published products that Marketing makes posts from.</summary>
/// <remarks>The catalogue stays the source of truth; a product it no longer lists, or withdrew, is marked so.</remarks>
public sealed partial class CatalogueSyncService(
    IProductRepository products,
    IAssetRepository storedAssets,
    IAssetService assets,
    HttpClient http,
    IOptions<MarketingOptions> options,
    TimeProvider? time = null,
    ILogger<CatalogueSyncService>? logger = null)
{
    /// <summary>The language whose published products Marketing copies.</summary>
    private const LocaleType ImportLocale = LocaleType.Uz;

    private const int Sha256HexLength = 64;

    private readonly CatalogueFeedClient _catalogue = new(http, options.Value);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ILogger _logger = logger ?? NullLogger<CatalogueSyncService>.Instance;

    /// <summary>Copies the published products, one at a time, and withdraws those no longer listed.</summary>
    /// <param name="ct">Token to stop the sync.</param>
    /// <param name="onCreated">Called with each new product's id once it is saved.</param>
    public async Task<CatalogueSyncReport> SyncAsync(
        CancellationToken ct,
        Func<string, CancellationToken, Task>? onCreated = null)
    {
        var feed = (await _catalogue.ReadAsync(ImportLocale, ct)).ValueOrThrow();
        var warnings = new List<string>();
        var created = new List<string>();
        int updated = 0, images = 0;
        foreach (var item in feed.Items)
        {
            if (await TrySaveAsync(item, warnings, ct) is not { } saved) continue;
            images += saved.StoredImages;
            if (!saved.IsNew)
            {
                updated++;
                continue;
            }

            created.Add(item.Key);
            if (onCreated is not null) await onCreated(item.Key, ct);
        }

        var withdrawn = await ApplyListingAsync(warnings, ct);
        return new CatalogueSyncReport(
            feed.Items.Count, created.Count, updated, images, [.. created], [], [.. warnings])
        {
            WithdrawnProductIds = [.. withdrawn],
        };
    }

    /// <summary>Saves one entry's product; null after naming a bad one in the warnings.</summary>
    private async Task<(bool IsNew, int StoredImages)?> TrySaveAsync(
        CatalogueFeedItemModel item,
        List<string> warnings,
        CancellationToken ct)
    {
        if (item.Product is not { } product)
        {
            warnings.Add($"{item.Key}: skipped, its entry in the catalogue feed is malformed.");
            LogProductSkipped(null, item.Key);
            return null;
        }

        try
        {
            return await SaveAsync(product, warnings, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            warnings.Add(exception is AppException refusal
                ? $"{item.Key}: skipped. {refusal.Error.Message}"
                : $"{item.Key}: skipped, it could not be saved.");
            LogProductSkipped(exception, item.Key);
            return null;
        }
    }

    /// <summary>Saves one product with its main image and model photo.</summary>
    private async Task<(bool IsNew, int StoredImages)> SaveAsync(
        CatalogueProductDto product,
        List<string> warnings,
        CancellationToken ct)
    {
        var main = product.Images.FirstOrDefault(image => image.Role == "cutout") ?? product.Images.FirstOrDefault()
            ?? throw new AppException(MarketingErrors.Refused("It has no image."));
        var front = (await StoreAsync(product.Id, "front", main, ct)).ValueOrThrow();
        var assetIds = new List<string> { front.AssetId };
        var stored = front.IsNew ? 1 : 0;

        if (product.Images.FirstOrDefault(image => image.Role == "model") is { } photo)
        {
            if ((await StoreAsync(product.Id, "reference", photo, ct)).IsFailure(out var error, out var model))
            {
                warnings.Add($"{product.Id}: saved without its model photo. {error.Message}");
            }
            else
            {
                assetIds.Add(model.AssetId);
                stored += model.IsNew ? 1 : 0;
            }
        }

        var isNew = await products.UpsertProductAsync(product.ToProduct(assetIds), ProductSourceType.Catalogue, ct);
        return (isNew, stored);
    }

    /// <summary>Brings listed products back, and withdraws those listed in no language after a whole read.</summary>
    private async Task<IReadOnlyList<string>> ApplyListingAsync(List<string> warnings, CancellationToken ct)
    {
        var listing = await _catalogue.ReadListingAsync(ct);
        await products.RestoreListedAsync(listing.ProductIds, ct);
        if (!listing.IsComplete)
        {
            warnings.Add($"Nothing was withdrawn. {listing.Gap}");
            return [];
        }

        var now = _time.GetUtcNow();
        var withdrawn = new List<string>();
        // Products of the retired Platform feed answer to the same listing.
        foreach (var source in (ProductSourceType[])[ProductSourceType.Catalogue, ProductSourceType.Platform])
            withdrawn.AddRange(await products.WithdrawAbsentAsync(source, listing.ProductIds, now, ct));
        return withdrawn;
    }

    /// <summary>Stores a feed image once; bytes already held are not downloaded again.</summary>
    private async Task<Result<(string AssetId, bool IsNew)>> StoreAsync(
        string productId,
        string role,
        CatalogueImageDto image,
        CancellationToken ct)
    {
        if (image.Sha256 is not { Length: Sha256HexLength } hash)
            return Result<(string, bool)>.Fail(MarketingErrors.Refused("The catalogue names no hash for the image."));

        var sha = hash.ToLowerInvariant();
        var firstId = $"{productId}-{(role == "front" ? "front" : "model")}";
        var laterId = $"{firstId}-{sha[..8]}";
        var first = await storedAssets.FindAssetAsync(firstId, ct);
        if (Holds(first, sha)) return Result<(string, bool)>.Ok((firstId, false));
        if (first is not null && Holds(await storedAssets.FindAssetAsync(laterId, ct), sha))
            return Result<(string, bool)>.Ok((laterId, false));

        if ((await _catalogue.DownloadAsync(image, ct)).IsFailure(out var error, out var bytes))
            return Result<(string, bool)>.Fail(error);

        try
        {
            var asset = await assets.SaveAsync(
                bytes,
                $"{sha}{(bytes is [0x89, ..] ? ".png" : ".jpg")}",
                $"Ocharo Catalogue {productId} · sha256 {sha}",
                role,
                ct,
                // An asset id keeps its first bytes for good; an image that changed takes an id of its own.
                first is null ? firstId : laterId);
            return Result<(string, bool)>.Ok((asset.Id, true));
        }
        catch (AppException exception)
        {
            return Result<(string, bool)>.Fail(exception.Error);
        }
    }

    /// <summary>Tells whether a stored asset holds the bytes a hash names.</summary>
    private static bool Holds(AssetRecord? record, string sha)
    {
        return record is not null && MarketingJson.Read<AssetModel>(record.Json).Sha256 == sha;
    }

    [LoggerMessage(EventId = 2401, Level = LogLevel.Warning,
        Message = "Catalogue product {ItemKey} skipped; the sync goes on with the rest")]
    private partial void LogProductSkipped(Exception? exception, string itemKey);
}
