using OcharoBlog.Application.Blog.Queries;
using OcharoBlog.Application.Blog.Site;
using OcharoBlog.Infrastructure.Blog.Extensions;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.QueryHandlers;

/// <summary>Handles <see cref="SiteExportGetQuery"/>.</summary>
internal sealed class SiteExportGetQueryHandler(SiteService site, SiteExportGate gate)
    : IQueryHandler<SiteExportGetQuery, AppResult<Stream>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<Stream>> HandleAsync(SiteExportGetQuery request, CancellationToken ct)
    {
        var export = await gate.RunAsync(() => site.ExportAsync(ct), ct);

        return export.ToAppResult();
    }
}
