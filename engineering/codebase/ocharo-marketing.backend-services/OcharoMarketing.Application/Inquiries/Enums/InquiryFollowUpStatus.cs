namespace OcharoMarketing.Application.Inquiries.Enums;

/// <summary>Refers to where an open enquiry's follow-up stands.</summary>
public enum InquiryFollowUpStatus
{
    /// <summary>Refers to a follow-up whose time has come.</summary>
    Due,

    /// <summary>Refers to a follow-up with a time, due or not.</summary>
    Scheduled,

    /// <summary>Refers to an enquiry nobody owns.</summary>
    Unassigned,
}
