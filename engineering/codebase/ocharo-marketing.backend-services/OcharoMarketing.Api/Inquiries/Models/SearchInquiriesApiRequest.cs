namespace OcharoMarketing.Api.Inquiries.Models;

/// <summary>Represents a search of the enquiries, with the filters and paging of the list.</summary>
/// <remarks>Prints none of its values: the text can be a visitor's phone number, and ASP.NET logs arguments.</remarks>
public sealed record SearchInquiriesApiRequest
{
    /// <summary>Gets the text to search for; none lists every enquiry.</summary>
    public string? Search { get; init; }

    /// <summary>Gets the status to keep; none keeps every status.</summary>
    public string? Status { get; init; }

    /// <summary>Gets the follow-up state to keep.</summary>
    public string? FollowUp { get; init; }

    /// <summary>Gets the page's first item.</summary>
    public int Offset { get; init; }

    /// <summary>Gets the page's size.</summary>
    public int Limit { get; init; } = 50;

    /// <inheritdoc />
    public override string ToString() => nameof(SearchInquiriesApiRequest);
}
