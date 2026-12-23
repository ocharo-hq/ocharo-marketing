namespace OcharoMarketing.Application.Inquiries.Models;

public sealed record InquiryFollowUp(string? AssignedTo, DateTimeOffset? FollowUpAt, string? NextStep)
{
    /// <inheritdoc />
    public override string ToString() => nameof(InquiryFollowUp);
}
