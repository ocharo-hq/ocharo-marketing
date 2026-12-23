using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Application.Posts.Repositories;

/// <summary>Accesses drafts, their revisions and the plans made from them.</summary>
public interface IPostRepository
{
    /// <summary>Lists the drafts nobody archived, last updated first.</summary>
    Task<IReadOnlyList<DraftModel>> GetDraftsAsync(CancellationToken cancellationToken);

    /// <summary>Reads the titles of the named drafts, archived ones included; an unknown id is left out.</summary>
    Task<IReadOnlyDictionary<string, string>> GetTitlesAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken);

    /// <summary>Lists the last updated drafts nobody archived, with the named ones however old.</summary>
    /// <param name="limit">The most drafts taken by their update time.</param>
    /// <param name="draftIds">The drafts to add.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    Task<IReadOnlyList<DraftModel>> GetLatestDraftsAsync(
        int limit,
        IReadOnlyCollection<string> draftIds,
        CancellationToken cancellationToken);

    /// <summary>Reads one page of drafts, last updated first.</summary>
    Task<PageDto<DraftModel>> GetDraftPageAsync(
        DraftFilterModel filter,
        IndexedPaginationModel page,
        CancellationToken cancellationToken);

    Task<DraftModel?> FindDraftAsync(string id, CancellationToken cancellationToken);
    Task<DraftModel?> FindRevisionAsync(string id, int revision, CancellationToken cancellationToken);

    /// <summary>Lists drafts as they were created, in the order named; a deleted one is left out.</summary>
    Task<IReadOnlyList<DraftModel>> GetFirstRevisionsAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken);

    /// <summary>Saves a new draft, or the next revision of one nobody changed or archived meanwhile.</summary>
    /// <param name="draft">The draft at its new revision.</param>
    /// <param name="expectedRevision">The revision it was read at; none for a new draft.</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    /// <param name="requiredAssetIds">The assets that must be stored and not archived when the draft lands.</param>
    Task<DraftModel> SaveDraftAsync(
        DraftModel draft,
        int? expectedRevision,
        CancellationToken cancellationToken,
        IReadOnlyCollection<string>? requiredAssetIds = null);

    /// <summary>Saves new drafts at their first revision, all of them or none.</summary>
    /// <param name="drafts">The drafts.</param>
    /// <param name="requiredAssetIds">The assets that must be stored and not archived when the drafts land.</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    Task CreateDraftRangeAsync(
        IReadOnlyCollection<DraftModel> drafts,
        IReadOnlyCollection<string> requiredAssetIds,
        CancellationToken cancellationToken);

    Task<DraftModel> ApproveDraftAsync(string id, int expectedRevision, CancellationToken cancellationToken);

    /// <summary>Archives a draft; refuses one a coming or unsettled plan uses, naming the plan.</summary>
    Task<DraftModel> ArchiveDraftAsync(string id, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Returns an archived draft to the list.</summary>
    Task<DraftModel> RestoreDraftAsync(string id, CancellationToken cancellationToken);

    /// <summary>Deletes a draft with its revisions, export records and import receipt; refuses a planned one.</summary>
    Task DeleteDraftAsync(string id, CancellationToken cancellationToken);

    /// <summary>Reads the receipt of an imported Studio export, or null.</summary>
    /// <param name="exportId">The export, which is also the id of the draft it became.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    Task<string?> FindImportReceiptAsync(string exportId, CancellationToken cancellationToken);

    /// <summary>Saves an imported draft with its receipt in one step; false when it was imported before.</summary>
    /// <param name="draft">The draft, under the export's id.</param>
    /// <param name="receiptJson">The receipt.</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    Task<bool> ImportDraftAsync(DraftModel draft, string receiptJson, CancellationToken cancellationToken);

    /// <summary>Lists every plan by time, each with its draft's title.</summary>
    Task<IReadOnlyList<ScheduleModel>> GetSchedulesAsync(CancellationToken cancellationToken);

    /// <summary>Lists the named plans in that order, each with its draft's title; an unknown id is left out.</summary>
    Task<IReadOnlyList<ScheduleModel>> GetSchedulesAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken);

    /// <summary>Lists the plans latest in time, soonest first, each with its draft's title.</summary>
    Task<IReadOnlyList<ScheduleModel>> GetLatestSchedulesAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Lists the plans nobody queued before their time, oldest first, with their drafts' titles.</summary>
    Task<IReadOnlyList<ScheduleModel>> GetOverdueSchedulesAsync(
        DateTimeOffset now,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>Reads one plan with its draft's title, or null.</summary>
    Task<ScheduleModel?> FindScheduleAsync(string id, CancellationToken cancellationToken);

    /// <summary>Reads one page of plans, latest first, each with its draft's title.</summary>
    Task<PageDto<ScheduleModel>> GetSchedulePageAsync(
        ScheduleFilterModel filter,
        IndexedPaginationModel page,
        CancellationToken cancellationToken);

    /// <summary>Saves a plan for a draft's approved current revision; refuses a taken channel and time.</summary>
    Task<ScheduleModel> ScheduleAsync(ScheduleModel schedule, CancellationToken cancellationToken);

    /// <summary>Moves a plan nothing was sent for, with its waiting delivery, to another time.</summary>
    /// <param name="id">The plan.</param>
    /// <param name="expectedAt">The time the caller saw; a plan at neither this nor the new one is refused.</param>
    /// <param name="scheduledAt">The new time.</param>
    /// <param name="now">The current time.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task<ScheduleModel> MoveScheduleAsync(
        string id,
        DateTimeOffset expectedAt,
        DateTimeOffset scheduledAt,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Cancels a plan without a delivery; refuses one that was queued meanwhile.</summary>
    /// <param name="id">The plan.</param>
    /// <param name="expectedAt">The time the caller saw; a plan that stands elsewhere is refused.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task<ScheduleModel> CancelScheduleAsync(
        string id,
        DateTimeOffset expectedAt,
        CancellationToken cancellationToken);
}
