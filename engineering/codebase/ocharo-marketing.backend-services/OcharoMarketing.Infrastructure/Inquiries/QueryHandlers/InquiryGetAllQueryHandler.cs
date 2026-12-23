using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Application.Inquiries.Queries;
using OcharoMarketing.Application.Inquiries.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Inquiries.QueryHandlers;

/// <summary>Handles <see cref="InquiryGetAllQuery"/>.</summary>
internal sealed class InquiryGetAllQueryHandler(IInquiryService inquiries)
    : IQueryHandler<InquiryGetAllQuery, AppResult<InquiryPage>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<InquiryPage>> HandleAsync(InquiryGetAllQuery request, CancellationToken ct)
    {
        var data = await inquiries.ListAsync(
            request.Status,
            request.Search,
            request.FollowUp,
            request.Offset,
            request.Limit,
            ct);

        return AppResult<InquiryPage>.Ok(data);
    }
}
