using OcharoMarketing.Application.Inquiries.Models;

namespace OcharoMarketing.Application.Inquiries.Repositories;

public interface IInquiryRepository
{
    Task<InquiryPage> ListAsync(InquiryCriteriaModel criteria, CancellationToken ct);
    Task<InquiryRecord?> FindAsync(string id, CancellationToken ct);
    Task InsertAsync(InquiryRecord record, CancellationToken ct);
    Task UpdateAsync(InquiryRecord record, int expectedRevision, InquiryActivity activity, CancellationToken ct);
    Task<InquiryActivityPage> ActivityAsync(
        string id,
        int offset,
        int limit,
        CancellationToken ct,
        int? beforeRevision = null);
}
