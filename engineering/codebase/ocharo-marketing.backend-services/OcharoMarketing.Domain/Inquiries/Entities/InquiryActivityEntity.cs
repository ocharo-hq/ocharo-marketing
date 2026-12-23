using OcharoMarketing.Domain.Inquiries.Enums;

namespace OcharoMarketing.Domain.Inquiries.Entities;

/// <summary>Represents one follow-up on an enquiry, kept as it was recorded.</summary>
public sealed class InquiryActivityEntity
{
    /// <summary>Gets or sets the enquiry.</summary>
    public string InquiryId { get; set; } = string.Empty;

    /// <summary>Gets or sets the enquiry's revision this follow-up made.</summary>
    public int Revision { get; set; }

    /// <summary>Gets or sets when the follow-up was recorded.</summary>
    public DateTimeOffset RecordedAt { get; set; }

    /// <summary>Gets or sets who recorded it.</summary>
    public string Actor { get; set; } = string.Empty;

    /// <summary>Gets or sets the status it left the enquiry at.</summary>
    public InquiryStatus Status { get; set; }

    /// <summary>Gets or sets the internal note it left.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets the follow-up's owner it left.</summary>
    public string? AssignedTo { get; set; }

    /// <summary>Gets or sets when the next follow-up is due.</summary>
    public DateTimeOffset? FollowUpAt { get; set; }

    /// <summary>Gets or sets what the owner does next.</summary>
    public string? NextStep { get; set; }
}
