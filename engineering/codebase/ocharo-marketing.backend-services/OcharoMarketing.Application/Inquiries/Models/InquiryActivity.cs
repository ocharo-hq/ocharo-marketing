using OcharoMarketing.Domain.Inquiries.Enums;

namespace OcharoMarketing.Application.Inquiries.Models;

public sealed record InquiryActivity(
    int Revision,
    DateTimeOffset RecordedAt,
    string Actor,
    InquiryStatus Status,
    string? Note,
    string? AssignedTo,
    DateTimeOffset? FollowUpAt,
    string? NextStep)
{
    /// <inheritdoc />
    public override string ToString() => nameof(InquiryActivity);
}
