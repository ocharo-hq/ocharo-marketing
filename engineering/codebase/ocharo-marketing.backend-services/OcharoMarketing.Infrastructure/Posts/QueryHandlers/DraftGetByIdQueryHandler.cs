using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Queries;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Infrastructure.Posts.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.QueryHandlers;

/// <summary>Handles <see cref="DraftGetByIdQuery"/>.</summary>
internal sealed class DraftGetByIdQueryHandler(IPostRepository posts, MarketingService marketing)
    : IQueryHandler<DraftGetByIdQuery, AppResult<DraftModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<DraftModel>> HandleAsync(DraftGetByIdQuery request, CancellationToken ct)
    {
        var draft = await posts.FindDraftAsync(request.Id, ct);
        if (draft is null)
            return AppResult<DraftModel>.Fail(MarketingErrors.NotFound("Draft not found."));

        return AppResult<DraftModel>.Ok(await marketing.ExplainLimitsAsync(draft, ct));
    }
}
