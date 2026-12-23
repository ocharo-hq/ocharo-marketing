namespace OcharoMarketing.Application.Inquiries.Models;

public sealed record InquiryPage(
    int Total,
    int Offset,
    int Limit,
    DateTimeOffset ObservedAt,
    IReadOnlyList<InquiryRecord> Items);
