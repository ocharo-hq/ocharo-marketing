using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Api.Inquiries.Extensions;
using OcharoMarketing.Api.Inquiries.Models;
using OcharoMarketing.Api.Inquiries.RateLimits;
using OcharoMarketing.Application.Inquiries.Commands;
using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Application.Inquiries.Queries;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Inquiries.Controllers;

/// <summary>Takes enquiries from the public form, and lets members review and follow them up.</summary>
[ApiController]
public sealed class InquiriesController(ISender sender) : ControllerBase
{
    [HttpPost("api/public/inquiries")]
    [EnableRateLimiting(InquiryRateLimitPolicy.Name)]
    [RequestSizeLimit(12_000)]
    public async Task<IActionResult> Submit(InquiryInput input, CancellationToken ct)
    {
        var result = await sender.SendAsync(new InquirySubmitCommand { Input = input }, ct);

        return result.Match<IActionResult>(
            ok => Accepted(new
            {
                reference = ok.Data.Id,
                reused = ok.Data.Reused,
                message = "Your enquiry is saved for Ocharo. No payment or order was placed.",
            }),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("api/marketing/inquiries")]
    public async Task<IActionResult> List(
        [FromQuery] string? status,
        [FromQuery] string? followUp,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var query = new InquiryGetAllQuery
        {
            Status = status,
            FollowUp = followUp,
            Offset = offset,
            Limit = limit,
        };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    /// <summary>Searches by a body: the text can be a phone number, and proxies keep addresses.</summary>
    [HttpPost("api/marketing/inquiries/search")]
    [ReadRoute]
    public async Task<IActionResult> Search(SearchInquiriesApiRequest request, CancellationToken ct)
    {
        var result = await sender.SendAsync(request.ToQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("api/marketing/inquiries/{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new InquiryGetByIdQuery { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("api/marketing/inquiries/{id}/activity")]
    public async Task<IActionResult> Activity(
        string id,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50,
        [FromQuery] int? beforeRevision = null,
        CancellationToken ct = default)
    {
        var query = new InquiryActivityGetQuery
        {
            Id = id,
            Offset = offset,
            Limit = limit,
            BeforeRevision = beforeRevision,
        };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPut("api/marketing/inquiries/{id}")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Update(
        string id,
        InquiryUpdate input,
        CancellationToken ct)
    {
        var command = new InquiryUpdateCommand { Id = id, Input = input, Actor = MarketingCaller.UserId(HttpContext) };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }
}
