using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OcharoBlog.Api.Blog.Extensions;
using OcharoBlog.Api.Blog.Requests;
using OcharoBlog.Application.Blog.Commands;
using OcharoBlog.Application.Blog.Models;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;
using WoD.Sdk.Beta.Be.Web.ProblemDetails;

namespace OcharoBlog.Api.Blog.Controllers;

/// <summary>Exposes visitors' enquiries over HTTP.</summary>
[ApiController]
public sealed class PublicInquiriesController(ISender sender) : ControllerBase
{
    /// <summary>Names the limit on how often one visitor may send an enquiry.</summary>
    public const string RateLimitPolicy = "public-inquiries";

    [HttpPost("/api/public/inquiries")]
    [EnableRateLimiting(RateLimitPolicy)]
    [RequestSizeLimit(12_000)]
    public async Task<IActionResult> Submit([FromBody] JsonElement input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await sender.SendAsync(new InquirySubmitCommand { Enquiry = input }, ct);

        return result.Match<IActionResult>(ok => Relay(ok.Data), fail => this.ToProblem(fail.Error));
    }

    /// <summary>Takes the enquiry form a browser sends without script, and answers with a page.</summary>
    [HttpPost("/api/public/inquiries")]
    [Consumes("application/x-www-form-urlencoded")]
    [DocumentResponses]
    [EnableRateLimiting(RateLimitPolicy)]
    [RequestSizeLimit(32_000)]
    public async Task<IActionResult> SubmitForm([FromForm] SubmitInquiryFormRequest input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await sender.SendAsync(new InquirySubmitCommand { Enquiry = input.ToEnquiry() }, ct);
        var (status, outcome) = result.Match(
            ok => Outcome(ok.Data, input),
            fail => (StatusCodes.Status503ServiceUnavailable,
                new InquiryOutcome(null, fail.Error.Message, input.ToForm(keepsId: true))));

        return await this.InquiryPageAsync(sender, status, outcome, ct);
    }

    /// <summary>Reads what Marketing's reply means to the visitor.</summary>
    private (int Status, InquiryOutcome Outcome) Outcome(InquiryReply reply, SubmitInquiryFormRequest input)
    {
        if (reply.IsAccepted) return (StatusCodes.Status200OK, new InquiryOutcome(reply.Reference));

        var problem = InquiryProblemRelay.Read(reply, HttpContext);
        var status = problem.Status ?? StatusCodes.Status503ServiceUnavailable;
        // An enquiry that may be saved keeps its id; a refused one is sent anew after its fields change.
        var keepsId = status is >= 500 or StatusCodes.Status429TooManyRequests;
        return (status, new InquiryOutcome(null, problem.Detail, input.ToForm(keepsId)));
    }

    private IActionResult Relay(InquiryReply reply)
    {
        if (reply.IsAccepted)
        {
            return new ContentResult
            {
                StatusCode = reply.StatusCode,
                ContentType = "application/json",
                Content = reply.Body,
            };
        }

        var problem = InquiryProblemRelay.Read(reply, HttpContext);
        return new ObjectResult(problem) { StatusCode = problem.Status };
    }
}
