using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Api.Posts.Models;
using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Queries;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Posts.Controllers;

/// <summary>Exposes drafts: review, approval, planning, export, archive, copies and the text scan.</summary>
[ApiController]
[Route("api/marketing")]
public sealed class DraftsController(ISender sender) : ControllerBase
{
    [HttpGet("drafts")]
    public async Task<IActionResult> GetDrafts(
        [FromQuery] DraftFilterModel filter,
        [FromQuery] PageApiRequest page,
        CancellationToken ct)
    {
        var query = new DraftGetAllQuery
        {
            Filter = filter,
            Page = IndexedPaginationModel.Resolve(page, PagingConstants.DefaultPageSize),
        };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("drafts/{id}")]
    public async Task<IActionResult> GetDraft(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new DraftGetByIdQuery { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("drafts")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> CreateDraft(DraftInput input, CancellationToken ct)
    {
        var command = new DraftSaveCommand
        {
            Id = null,
            Input = input,
            WriteOperation = MarketingCaller.Operation(HttpContext, input.OperationId),
        };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPut("drafts/{id}")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> UpdateDraft(
        string id,
        DraftInput input,
        CancellationToken ct)
    {
        var result = await sender.SendAsync(new DraftSaveCommand { Id = id, Input = input }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("drafts/{id}/approve")]
    [WritePermission(MarketingAccess.ApprovePermission)]
    public async Task<IActionResult> ApproveDraft(
        string id,
        RevisionInput input,
        CancellationToken ct)
    {
        var command = new DraftApproveCommand { Id = id, ExpectedRevision = input.ExpectedRevision };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("drafts/{id}/schedule")]
    [WritePermission(MarketingAccess.ApprovePermission)]
    public async Task<IActionResult> ScheduleDraft(
        string id,
        ScheduleInput input,
        CancellationToken ct)
    {
        var result = await sender.SendAsync(new DraftScheduleCommand { Id = id, Input = input }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("drafts/{id}/duplicate")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> DuplicateDraft(string id, DuplicateDraftInput input, CancellationToken ct)
    {
        var command = new DraftDuplicateCommand
        {
            Id = id,
            WriteOperation = MarketingCaller.Operation(HttpContext, input.OperationId),
        };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("drafts/{id}/archive")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> ArchiveDraft(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new DraftArchiveCommand { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("drafts/{id}/restore")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> RestoreDraft(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new DraftRestoreCommand { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpDelete("drafts/{id}")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> DeleteDraft(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new DraftDeleteCommand { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => NoContent(),
            fail => this.ToProblem(fail.Error));
    }

    /// <summary>Downloads an approved revision's ZIP as bytes: <c>fetch()</c> cannot follow a Files link.</summary>
    [HttpGet("drafts/{id}/export")]
    public async Task<IActionResult> Export(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new DraftExportGetQuery { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => File(ok.Data, "application/zip", $"ocharo-draft-{id}.zip"),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("scan")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Scan(TextInput input, CancellationToken ct)
    {
        var result = await sender.SendAsync(new TextScanQuery { Text = input.Text }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }
}
