using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Site;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Application.Blog.Queries;

/// <summary>Represents a query to get the page a visitor sees after sending an enquiry without script.</summary>
public sealed record InquiryPageGetQuery : IQuery<AppResult<SitePage>>
{
    /// <summary>Gets what became of the enquiry.</summary>
    public required InquiryOutcome Outcome { get; init; }
}
