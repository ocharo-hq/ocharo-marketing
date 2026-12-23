using Microsoft.AspNetCore.Mvc;
using OcharoBlog.Api.Blog.Extensions;
using OcharoBlog.Application.Blog.Queries;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;
using WoD.Sdk.Beta.Be.Web.ProblemDetails;
using WoD.Sdk.Beta.Be.Web.SecureHeaders;

namespace OcharoBlog.Api.Blog.Controllers;

/// <summary>Exposes the public apps Atlas, Wear and the Catalogue over HTTP, with their previews and static
/// exports.</summary>
[ApiController]
public sealed class PublicationsController(ISender sender) : ControllerBase
{
    /// <summary>Renders a public app's page; a miss answers the app's own not-found page as a document.</summary>
    [HttpGet("/{publication:regex(^(atlas|wear|catalogue)$)}")]
    [HttpGet("/{publication:regex(^(atlas|wear|catalogue)$)}/{**tail}")]
    [HttpHead("/{publication:regex(^(atlas|wear|catalogue)$)}")]
    [HttpHead("/{publication:regex(^(atlas|wear|catalogue)$)}/{**tail}")]
    [DocumentResponses]
    public Task<IActionResult> Public(string publication, string? tail, CancellationToken ct)
    {
        return RenderAsync(publication, tail, false, ct);
    }

    [HttpGet("/preview/apps/{publication:regex(^(atlas|wear|catalogue)$)}")]
    [HttpGet("/preview/apps/{publication:regex(^(atlas|wear|catalogue)$)}/{**tail}")]
    [SecureHeaderOverride(StudioPreviewFraming.FrameOptionsHeader, StudioPreviewFraming.SameOrigin)]
    [SecureHeaderOverride(StudioPreviewFraming.PolicyHeader, StudioPreviewFraming.Policy)]
    public Task<IActionResult> Preview(string publication, string? tail, CancellationToken ct)
    {
        return RenderAsync(publication, tail, true, ct);
    }

    [HttpGet("/api/blog/export/{publication:regex(^(atlas|wear|catalogue)$)}.zip")]
    public async Task<IActionResult> Export(string publication, [FromQuery] string? locale, CancellationToken ct)
    {
        var query = new PublicationExportGetQuery { Publication = publication, Locale = locale ?? "en" };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => File(ok.Data, "application/zip", $"ocharo-{publication}.zip"),
            fail => this.ToProblem(fail.Error));
    }

    private async Task<IActionResult> RenderAsync(string publication, string? tail, bool preview, CancellationToken ct)
    {
        var path = "/" + publication + "/" + tail;
        if (path.EndsWith('/') == false && !Path.HasExtension(path))
            return RedirectPermanent(Request.Path + "/" + Request.QueryString);
        var query = new PublicationPageGetQuery
        {
            Path = path,
            Arguments = Request.Query.ToDictionary(x => x.Key, x => x.Value.ToString()),
            Preview = preview,
        };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok =>
            {
                // Only a preview has no page for a miss, and keeps its bare 404.
                if (ok.Data.Page is not { } page) return NotFound();

                // An editor's preview shows the page itself; only the public address answers 503.
                var answer = preview ? Content(page.Content, page.ContentType) : this.Answer(page);
                // A withdrawn release disappears at once, so no copy of a catalogue page is kept.
                if (preview || (publication == "catalogue" && page.Version is null))
                    Response.Headers.CacheControl = "no-store";
                return answer;
            },
            fail => this.ToProblem(fail.Error));
    }
}
