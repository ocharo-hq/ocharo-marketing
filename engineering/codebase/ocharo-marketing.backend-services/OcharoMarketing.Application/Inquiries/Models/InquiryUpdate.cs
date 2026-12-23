namespace OcharoMarketing.Application.Inquiries.Models;

public sealed record InquiryUpdate(int ExpectedRevision, string Status, string? Note, InquiryFollowUp? FollowUp = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(InquiryUpdate);
}
