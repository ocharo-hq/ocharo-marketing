using OcharoMarketing.Domain.Inquiries.Enums;

namespace OcharoMarketing.Application.Inquiries.Models;

public sealed record InquiryRecord(
    string Id,
    string Fingerprint,
    string Name,
    InquiryContactMethod ContactMethod,
    string Contact,
    string Message,
    string SourcePath,
    string? ProductId,
    bool Consent,
    DateTimeOffset CreatedAt,
    InquiryStatus Status,
    int Revision,
    string? Note = null,
    DateTimeOffset? UpdatedAt = null,
    string? AssignedTo = null,
    DateTimeOffset? FollowUpAt = null,
    string? NextStep = null,
    bool IsProductUnverified = false)
{
    /// <inheritdoc />
    public override string ToString() => nameof(InquiryRecord);
}
