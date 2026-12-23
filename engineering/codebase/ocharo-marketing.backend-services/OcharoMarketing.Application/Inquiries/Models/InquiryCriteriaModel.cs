using OcharoMarketing.Application.Inquiries.Enums;
using OcharoMarketing.Domain.Inquiries.Enums;

namespace OcharoMarketing.Application.Inquiries.Models;

/// <summary>Represents which enquiries a page holds.</summary>
public sealed record InquiryCriteriaModel
{
    /// <summary>Gets the status to keep; null keeps every status.</summary>
    public InquiryStatus? Status { get; init; }

    /// <summary>Gets the follow-up status to keep; null keeps every enquiry.</summary>
    public InquiryFollowUpStatus? FollowUpStatus { get; init; }

    /// <summary>Gets the text an enquiry must hold; null keeps every enquiry.</summary>
    public string? SearchText { get; init; }

    /// <summary>Gets the instant follow-ups are due by.</summary>
    public required DateTimeOffset ObservedAt { get; init; }

    /// <summary>Gets how many enquiries come before the page.</summary>
    public required int Offset { get; init; }

    /// <summary>Gets the page's size.</summary>
    public required int Limit { get; init; }

    /// <inheritdoc />
    public override string ToString() => nameof(InquiryCriteriaModel);
}
