using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Application.Inquiries.Queries;
using OcharoMarketing.Application.Inquiries.Repositories;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Inquiries.QueryHandlers;

/// <summary>Handles <see cref="InquiryGetByIdQuery"/>.</summary>
internal sealed class InquiryGetByIdQueryHandler(IInquiryRepository inquiries)
    : IQueryHandler<InquiryGetByIdQuery, AppResult<InquiryRecord>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<InquiryRecord>> HandleAsync(InquiryGetByIdQuery request, CancellationToken ct)
    {
        var inquiry = await inquiries.FindAsync(request.Id, ct);

        return inquiry is null
            ? AppResult<InquiryRecord>.Fail(MarketingErrors.NotFound("Enquiry not found."))
            : AppResult<InquiryRecord>.Ok(inquiry);
    }
}
