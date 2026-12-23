using OcharoMarketing.Domain.Inquiries.Enums;

namespace OcharoMarketing.Domain.Inquiries.Entities;

/// <summary>Represents a visitor's enquiry and where its follow-up stands.</summary>
public sealed class InquiryEntity
{
    /// <summary>Gets or sets the submission's reference, which a repeated submission carries again.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the SHA-256 of what the visitor sent.</summary>
    public string Fingerprint { get; set; } = string.Empty;

    /// <summary>Gets or sets the visitor's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the way the visitor asked to be answered.</summary>
    public InquiryContactMethod ContactMethod { get; set; }

    /// <summary>Gets or sets the address, username or number to answer on.</summary>
    public string Contact { get; set; } = string.Empty;

    /// <summary>Gets or sets the visitor's message.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Gets or sets the public page the enquiry came from.</summary>
    public string SourcePath { get; set; } = string.Empty;

    /// <summary>Gets or sets the piece the enquiry is about.</summary>
    public string? ProductId { get; set; }

    /// <summary>Gets or sets whether the catalogue could not confirm the piece when the enquiry arrived.</summary>
    public bool IsProductUnverified { get; set; }

    /// <summary>Gets or sets whether the visitor agreed to be contacted.</summary>
    public bool HasConsent { get; set; }

    /// <summary>Gets or sets how far the enquiry has been answered.</summary>
    public InquiryStatus Status { get; set; }

    /// <summary>Gets or sets the revision, which grows with every follow-up.</summary>
    public int Revision { get; set; }

    /// <summary>Gets or sets the operators' internal note.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets who owns the follow-up.</summary>
    public string? AssignedTo { get; set; }

    /// <summary>Gets or sets when the follow-up is due.</summary>
    public DateTimeOffset? FollowUpAt { get; set; }

    /// <summary>Gets or sets what the owner does next.</summary>
    public string? NextStep { get; set; }

    /// <summary>Gets or sets when the enquiry arrived.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when an operator last updated the enquiry.</summary>
    public DateTimeOffset? UpdatedAt { get; set; }
}
