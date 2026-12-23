using OcharoBlog.Application.Blog.Queries;
using OcharoBlog.Application.Blog.Site;
using OcharoBlog.Infrastructure.Blog.Extensions;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.QueryHandlers;

/// <summary>Handles <see cref="PublicationExportGetQuery"/>.</summary>
internal sealed class PublicationExportGetQueryHandler(PublicationSiteService publications, SiteExportGate gate)
    : IQueryHandler<PublicationExportGetQuery, AppResult<Stream>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<Stream>> HandleAsync(PublicationExportGetQuery request, CancellationToken ct)
    {
        var export = await gate.RunAsync(
            () => publications.ExportAsync(request.Publication, ct, request.Locale),
            ct);

        return export.ToAppResult();
    }
}
