using OcharoMarketing.Application.Automation.Commands;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Automation.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Automation.CommandHandlers;

/// <summary>Handles <see cref="ProductDraftsCreateCommand"/>.</summary>
internal sealed class ProductDraftsCreateCommandHandler(
    AutomationService automation,
    IWriteOperationRepository operations)
    : ICommandHandler<ProductDraftsCreateCommand, AppResult<DraftModel[]>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<DraftModel[]>> HandleAsync(
        ProductDraftsCreateCommand request,
        CancellationToken ct)
    {
        var data = await operations.RunAsync(
            request.WriteOperation,
            WriteOperationType.ProductDraftsCreate,
            request.Input,
            token => automation.CreateDraftsAsync(request.Input, token),
            ct);

        return AppResult<DraftModel[]>.Ok(data);
    }
}
