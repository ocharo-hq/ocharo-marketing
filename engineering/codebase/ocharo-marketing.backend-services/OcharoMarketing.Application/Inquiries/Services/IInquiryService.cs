using OcharoMarketing.Application.Inquiries.Models;

namespace OcharoMarketing.Application.Inquiries.Services;

/// <summary>Defines taking consented enquiries and following them up; it never sends a message.</summary>
public interface IInquiryService
{
    /// <summary>Saves an enquiry once per submission reference, and says whether it was saved before.</summary>
    /// <param name="input">The enquiry as its form sent it.</param>
    /// <param name="ct">Token to cancel the save.</param>
    Task<InquirySubmissionModel> SubmitAsync(InquiryInput input, CancellationToken ct);

    /// <summary>Reads one page of enquiries, newest first, or by due time when a follow-up is asked for.</summary>
    /// <param name="status">The status to keep; none keeps all.</param>
    /// <param name="search">The text to search for; none keeps all.</param>
    /// <param name="followUp">The follow-up state to keep; none keeps all.</param>
    /// <param name="offset">The page's first item.</param>
    /// <param name="limit">The page's size, up to 100.</param>
    /// <param name="ct">Token to cancel the read.</param>
    Task<InquiryPage> ListAsync(
        string? status,
        string? search,
        string? followUp,
        int offset,
        int limit,
        CancellationToken ct);

    /// <summary>Saves an operator's follow-up and records it; refuses one made on an earlier revision.</summary>
    /// <param name="id">The enquiry.</param>
    /// <param name="input">The change, with the revision it was made on.</param>
    /// <param name="ct">Token to cancel the save.</param>
    /// <param name="actor">The operator; none for a local run.</param>
    Task<InquiryRecord> UpdateAsync(string id, InquiryUpdate input, CancellationToken ct, string? actor = null);

    /// <summary>Reads one page of an enquiry's follow-ups, latest first, by offset or below a revision.</summary>
    /// <param name="id">The enquiry.</param>
    /// <param name="offset">The page's first item.</param>
    /// <param name="limit">The page's size, up to 100.</param>
    /// <param name="ct">Token to cancel the read.</param>
    /// <param name="beforeRevision">The revision the page starts below; only without an offset.</param>
    Task<InquiryActivityPage> ActivityAsync(
        string id,
        int offset,
        int limit,
        CancellationToken ct,
        int? beforeRevision = null);
}
