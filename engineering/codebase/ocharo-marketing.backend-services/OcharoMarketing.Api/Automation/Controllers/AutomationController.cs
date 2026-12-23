using OcharoMarketing.Api.Access;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Application.Automation.Commands;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Automation.Queries;
using OcharoMarketing.Domain.Core.Enums;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Automation.Controllers;

/// <summary>Catalogue sync, bulk post creation, posting slots and blog-story posts.</summary>
[ApiController]
[Route("api/marketing")]
public sealed class AutomationController(ISender sender) : ControllerBase
{
    [HttpPost("catalogue/sync")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> SyncCatalogue(CancellationToken ct)
    {
        var result = await sender.SendAsync(new CatalogueSyncCommand(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("automation/status")]
    public async Task<IActionResult> Status(CancellationToken ct)
    {
        var result = await sender.SendAsync(new AutomationRunGetQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("automation")]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await sender.SendAsync(new AutomationSettingsGetQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPut("automation")]
    [WritePermission(MarketingAccess.ApprovePermission)]
    public async Task<IActionResult> Save(AutomationSettingsModel settings, CancellationToken ct)
    {
        var result = await sender.SendAsync(new AutomationSettingsSaveCommand { Settings = settings }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("automation/fill")]
    [WritePermission(MarketingAccess.ApprovePermission)]
    public async Task<IActionResult> Fill(FillInput input, CancellationToken ct)
    {
        var command = new PostingSlotsFillCommand
        {
            Days = input.Days,
            WriteOperation = MarketingCaller.Operation(HttpContext, input.OperationId),
        };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("automation/drafts")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> CreateDrafts(BulkDraftInput input, CancellationToken ct)
    {
        var command = new ProductDraftsCreateCommand
        {
            Input = input,
            WriteOperation = MarketingCaller.Operation(HttpContext, input.OperationId),
        };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("automation/caption")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Caption(CaptionInput input, CancellationToken ct)
    {
        var query = new CaptionGetQuery { ProductId = input.ProductId, Locale = input.Locale };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => Ok(new { caption = ok.Data }),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("blog/stories")]
    public async Task<IActionResult> Stories(CancellationToken ct)
    {
        var result = await sender.SendAsync(new BlogStoryGetAllQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("blog/stories/draft")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> StoryDraft(StoryDraftInput input, CancellationToken ct)
    {
        var command = new BlogStoryDraftCreateCommand
        {
            Input = input,
            WriteOperation = MarketingCaller.Operation(HttpContext, input.OperationId),
        };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    public sealed record FillInput([property: JsonRequired] Guid OperationId, int Days = 14);
    public sealed record CaptionInput(string ProductId, [property: JsonRequired] LocaleType Locale);
}
