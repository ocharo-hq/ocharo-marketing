using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Queries;
using OcharoBlog.Application.Blog.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.QueryHandlers;

/// <summary>Handles <see cref="TopicGetAllQuery"/>.</summary>
internal sealed class TopicGetAllQueryHandler(TopicService topics)
    : IQueryHandler<TopicGetAllQuery, AppResult<IReadOnlyList<TopicModel>>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<IReadOnlyList<TopicModel>>> HandleAsync(
        TopicGetAllQuery request,
        CancellationToken ct)
    {
        return AppResult<IReadOnlyList<TopicModel>>.Ok(await topics.GetAllAsync(ct));
    }
}
