using OcharoBlog.Application.Blog.Queries;
using OcharoBlog.Application.Blog.Site;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.QueryHandlers;

/// <summary>Handles <see cref="InquiryPageGetQuery"/>.</summary>
internal sealed class InquiryPageGetQueryHandler(PublicationSiteService publications)
    : IQueryHandler<InquiryPageGetQuery, AppResult<SitePage>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<SitePage>> HandleAsync(InquiryPageGetQuery request, CancellationToken ct)
    {
        return AppResult<SitePage>.Ok(await publications.RenderInquiryAsync(request.Outcome, ct));
    }
}
