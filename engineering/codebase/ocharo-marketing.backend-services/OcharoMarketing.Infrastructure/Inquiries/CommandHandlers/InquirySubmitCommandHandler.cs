using OcharoMarketing.Application.Inquiries.Commands;
using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Application.Inquiries.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Inquiries.CommandHandlers;

/// <summary>Handles <see cref="InquirySubmitCommand"/>.</summary>
internal sealed class InquirySubmitCommandHandler(IInquiryService inquiries)
    : ICommandHandler<InquirySubmitCommand, AppResult<InquirySubmissionModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<InquirySubmissionModel>> HandleAsync(
        InquirySubmitCommand request,
        CancellationToken ct)
    {
        var submission = await inquiries.SubmitAsync(request.Input, ct);

        return AppResult<InquirySubmissionModel>.Ok(submission);
    }
}
