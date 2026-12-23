using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Queries;
using OcharoBlog.Application.Blog.Site;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.QueryHandlers;

/// <summary>Handles <see cref="PublicationPageGetQuery"/>.</summary>
internal sealed class PublicationPageGetQueryHandler(PublicationSiteService publications)
    : IQueryHandler<PublicationPageGetQuery, AppResult<SitePageLookup>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<SitePageLookup>> HandleAsync(PublicationPageGetQuery request, CancellationToken ct)
    {
        var page = await publications.RenderAsync(request.Path, request.Arguments, ct, request.Preview);
        if (page is null && !request.Preview)
            page = await publications.RenderNotFoundAsync(request.Path, request.Arguments, ct);

        return AppResult<SitePageLookup>.Ok(new SitePageLookup(page));
    }
}
