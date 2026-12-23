using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Generations.Commands;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Domain.Core.Enums;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Generations.CommandHandlers;

/// <summary>Handles <see cref="TextAssistCommand"/>.</summary>
internal sealed class TextAssistCommandHandler(
    ITextAssistanceService assistance,
    IWriteOperationRepository operations)
    : ICommandHandler<TextAssistCommand, AppResult<TextAssistanceModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<TextAssistanceModel>> HandleAsync(
        TextAssistCommand request,
        CancellationToken ct)
    {
        var data = await operations.RunPaidAsync(
            request.WriteOperation,
            WriteOperationType.TextAssist,
            new { request.Prompt, request.Operation, request.Locale },
            token => assistance.AssistAsync(request.Prompt, request.Operation, request.Locale, token),
            ct);

        return AppResult<TextAssistanceModel>.Ok(data);
    }
}
