using OcharoBlog.Application.Blog.Commands;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Infrastructure.Blog.Extensions;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.CommandHandlers;

/// <summary>Handles <see cref="TopicSaveCommand"/>.</summary>
internal sealed class TopicSaveCommandHandler(TopicService topics)
    : ICommandHandler<TopicSaveCommand, AppResult<TopicModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<TopicModel>> HandleAsync(TopicSaveCommand request, CancellationToken ct)
    {
        if (request.SortOrder is not { } sortOrder)
            return AppResult<TopicModel>.Fail(
                BlogErrors.Invalid("Give the topic its place in the order, as a whole number."));
        var topic = new TopicDocument(
            request.Key,
            request.Name ?? "",
            request.Short ?? "",
            request.Description ?? "",
            sortOrder,
            request.Translations);

        return (await topics.SaveAsync(topic, request.ExpectedRevision, ct)).ToAppResult();
    }
}
