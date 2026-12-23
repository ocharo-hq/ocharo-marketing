using OcharoMarketing.Application.Automation.Commands;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Automation.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Automation.CommandHandlers;

/// <summary>Handles <see cref="PostingSlotsFillCommand"/>.</summary>
internal sealed class PostingSlotsFillCommandHandler(
    AutomationService automation,
    IWriteOperationRepository operations)
    : ICommandHandler<PostingSlotsFillCommand, AppResult<SlotFillReport>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<SlotFillReport>> HandleAsync(PostingSlotsFillCommand request, CancellationToken ct)
    {
        var outcome = await operations.RunAsync(
            request.WriteOperation,
            WriteOperationType.SlotFill,
            request.Days,
            token => automation.FillAsync(request.Days, token),
            ct);

        return AppResult<SlotFillReport>.Ok(await automation.ReportAsync(outcome, ct));
    }
}
