using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Automation.Queries;
using OcharoMarketing.Infrastructure.Automation.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Automation.QueryHandlers;

/// <summary>Handles <see cref="BlogStoryGetAllQuery"/>.</summary>
internal sealed class BlogStoryGetAllQueryHandler(BlogStoryService blog)
    : IQueryHandler<BlogStoryGetAllQuery, AppResult<BlogStoryModel[]>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<BlogStoryModel[]>> HandleAsync(BlogStoryGetAllQuery request, CancellationToken ct)
    {
        var data = await blog.ListAsync(ct);

        return AppResult<BlogStoryModel[]>.Ok(data);
    }
}
