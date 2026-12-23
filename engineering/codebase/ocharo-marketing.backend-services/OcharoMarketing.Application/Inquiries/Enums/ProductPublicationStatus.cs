namespace OcharoMarketing.Application.Inquiries.Enums;

/// <summary>Refers to where the catalogue holds a piece when an enquiry about it arrives.</summary>
public enum ProductPublicationStatus
{
    /// <summary>Refers to a piece the catalogue could not answer for.</summary>
    Unknown,

    /// <summary>Refers to a piece the catalogue lists.</summary>
    Published,

    /// <summary>Refers to a piece a whole catalogue read did not list.</summary>
    NotPublished,
}
