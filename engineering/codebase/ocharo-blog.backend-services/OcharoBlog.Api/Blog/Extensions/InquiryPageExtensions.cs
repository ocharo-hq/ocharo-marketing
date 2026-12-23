using Microsoft.AspNetCore.Mvc;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Queries;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoBlog.Api.Blog.Extensions;

/// <summary>Extends the enquiry controller with the page a form sent without script is answered with.</summary>
public static class InquiryPageExtensions
{
    /// <summary>Answers with the page that says what became of an enquiry.</summary>
    /// <param name="controller">The controller handling the request.</param>
    /// <param name="sender">The mediator the page is asked for through.</param>
    /// <param name="status">The HTTP status the enquiry got.</param>
    /// <param name="outcome">What the page says.</param>
    /// <param name="ct">The request's cancellation.</param>
    public static async Task<IActionResult> InquiryPageAsync(
        this ControllerBase controller,
        ISender sender,
        int status,
        InquiryOutcome outcome,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(sender);

        var result = await sender.SendAsync(new InquiryPageGetQuery { Outcome = outcome }, ct);

        return result.Match<IActionResult>(
            ok => new ContentResult
            {
                StatusCode = status,
                Content = ok.Data.Content,
                ContentType = ok.Data.ContentType,
            },
            fail => controller.ToProblem(fail.Error));
    }
}
