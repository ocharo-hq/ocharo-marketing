using OcharoMarketing.Application.Inquiries.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Inquiries.Queries;

/// <summary>Represents a query for a page of enquiries.</summary>
/// <remarks>Prints none of its values: the text can be a visitor's phone number.</remarks>
public sealed record InquiryGetAllQuery : IQuery<AppResult<InquiryPage>>
{
    /// <summary>Gets the status to keep; none keeps every status.</summary>
    public string? Status { get; init; }

    /// <summary>Gets the text to search for.</summary>
    public string? Search { get; init; }

    /// <summary>Gets the follow-up state to keep.</summary>
    public string? FollowUp { get; init; }

    /// <summary>Gets the page's first item.</summary>
    public required int Offset { get; init; }

    /// <summary>Gets the page's size.</summary>
    public required int Limit { get; init; }

    /// <inheritdoc />
    public override string ToString() => nameof(InquiryGetAllQuery);
}
