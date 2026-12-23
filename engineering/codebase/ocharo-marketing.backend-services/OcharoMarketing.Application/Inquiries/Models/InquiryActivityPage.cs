namespace OcharoMarketing.Application.Inquiries.Models;

public sealed record InquiryActivityPage(
    int Total,
    int Offset,
    int Limit,
    IReadOnlyList<InquiryActivity> Items,
    int? NextBeforeRevision = null);
