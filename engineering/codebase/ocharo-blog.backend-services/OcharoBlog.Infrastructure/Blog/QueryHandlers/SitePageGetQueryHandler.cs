using OcharoBlog.Application.Blog.Queries;
using OcharoBlog.Application.Blog.Site;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.QueryHandlers;

/// <summary>Handles <see cref="SitePageGetQuery"/>.</summary>
internal sealed class SitePageGetQueryHandler(SiteService site, SitemapService sitemap)
    : IQueryHandler<SitePageGetQuery, AppResult<SitePage>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<SitePage>> HandleAsync(SitePageGetQuery request, CancellationToken ct)
    {
        var page = request.Path == "/sitemap.xml" ? await sitemap.RenderAsync(ct) : null;

        return AppResult<SitePage>.Ok(page ?? await site.RenderAsync(request.Path, ct));
    }
}
