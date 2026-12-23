using OcharoMarketing.Application.Automation.Commands;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Posts.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Automation.CommandHandlers;

/// <summary>Handles <see cref="BlogStoryDraftCreateCommand"/>.</summary>
internal sealed class BlogStoryDraftCreateCommandHandler(
    BlogStoryService blog,
    MarketingService posts,
    IWriteOperationRepository operations)
    : ICommandHandler<BlogStoryDraftCreateCommand, AppResult<DraftModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<DraftModel>> HandleAsync(BlogStoryDraftCreateCommand request, CancellationToken ct)
    {
        var id = await operations.RunAsync(
            request.WriteOperation,
            WriteOperationType.StoryDraftCreate,
            request.Input,
            async token => (await blog.DraftAsync(request.Input, token)).Id,
            ct);

        return AppResult<DraftModel>.Ok((await posts.GetCreatedAsync([id], ct))[0]);
    }
}
