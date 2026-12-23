using OcharoMarketing.Application.Inquiries.Queries;
using OcharoMarketing.Api.Inquiries.Models;

namespace OcharoMarketing.Api.Inquiries.Extensions;

/// <summary>Maps a search body to its query.</summary>
internal static class SearchInquiriesApiRequestExtensions
{
    internal static InquiryGetAllQuery ToQuery(this SearchInquiriesApiRequest request)
    {
        return new InquiryGetAllQuery
        {
            Search = request.Search,
            Status = request.Status,
            FollowUp = request.FollowUp,
            Offset = request.Offset,
            Limit = request.Limit,
        };
    }
}
