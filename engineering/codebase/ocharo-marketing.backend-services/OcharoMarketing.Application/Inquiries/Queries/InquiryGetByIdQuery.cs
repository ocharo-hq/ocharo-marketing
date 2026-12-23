using OcharoMarketing.Application.Inquiries.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Inquiries.Queries;

/// <summary>Represents a query for one enquiry.</summary>
public sealed record InquiryGetByIdQuery : IQuery<AppResult<InquiryRecord>>
{
    /// <summary>Gets the enquiry.</summary>
    public required string Id { get; init; }
}
