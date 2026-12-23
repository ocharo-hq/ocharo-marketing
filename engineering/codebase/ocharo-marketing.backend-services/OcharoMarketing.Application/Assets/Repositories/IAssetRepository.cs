using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Domain.Assets.Entities;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Application.Assets.Repositories;

/// <summary>Accesses stored assets and the export files of approved drafts.</summary>
public interface IAssetRepository
{
    /// <summary>Lists the named assets, archived ones included; an unknown id is left out.</summary>
    Task<IReadOnlyList<AssetModel>> GetAssetsAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken);

    /// <summary>Lists the newest assets nobody archived, with the named ones however old.</summary>
    /// <param name="limit">The most assets taken by their age.</param>
    /// <param name="ids">The assets to add, archived or not.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    Task<IReadOnlyList<AssetModel>> GetLatestAssetsAsync(
        int limit,
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken);

    /// <summary>Reads one page of assets, newest first; one stored before its age was recorded comes last.</summary>
    Task<PageDto<AssetModel>> GetAssetPageAsync(
        AssetFilterModel filter,
        IndexedPaginationModel page,
        CancellationToken cancellationToken);

    Task<AssetRecord?> FindAssetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Saves an asset unless its id is taken, and returns the stored one, a parallel save's or this.</summary>
    /// <param name="asset">The asset.</param>
    /// <param name="blobPath">The local blob; empty for an asset in WoD Files.</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    /// <param name="fileId">The WoD Files file; none for a local blob.</param>
    Task<AssetRecord> SaveAssetAsync(
        AssetModel asset,
        string blobPath,
        CancellationToken cancellationToken,
        string? fileId = null);

    /// <summary>Archives an asset; refuses one a product, an open draft or a coming plan uses, naming them.</summary>
    Task<AssetModel> ArchiveAssetAsync(string id, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Returns an archived asset to the list.</summary>
    Task<AssetModel> RestoreAssetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Deletes an asset's record and returns it; refuses one anything still names, naming the users.</summary>
    Task<AssetRecord> DeleteAssetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Lists what each rendered card shows; a card no finished job made is left out.</summary>
    Task<IReadOnlyList<CardOriginModel>> GetCardOriginsAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken);

    /// <summary>Lists the assets stored before WoD Files, which still have no file id.</summary>
    Task<IReadOnlyList<AssetRecord>> GetAssetsWithoutFileAsync(CancellationToken cancellationToken);
    /// <summary>Records the WoD Files file that holds an asset's bytes.</summary>
    Task SetAssetFileAsync(string id, string fileId, CancellationToken cancellationToken);
    /// <summary>Finds the WoD Files file of a draft revision's export; null while none was recorded.</summary>
    Task<ExportFileRecord?> FindExportFileAsync(string draftId, int revision, CancellationToken cancellationToken);
    /// <summary>Records a revision's export file and returns the one recorded first, which stays.</summary>
    Task<ExportFileRecord> SaveExportFileAsync(ExportFileRecord file, CancellationToken cancellationToken);
}
