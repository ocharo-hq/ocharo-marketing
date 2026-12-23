namespace OcharoMarketing.Domain.Inquiries.Enums;

/// <summary>Refers to how far an enquiry has been answered.</summary>
public enum InquiryStatus
{
    /// <summary>Refers to an enquiry nobody has answered.</summary>
    New,

    /// <summary>Refers to an enquiry whose sender was contacted.</summary>
    Contacted,

    /// <summary>Refers to an enquiry likely to become an order.</summary>
    Qualified,

    /// <summary>Refers to an enquiry that needs nothing more.</summary>
    Closed,
}
