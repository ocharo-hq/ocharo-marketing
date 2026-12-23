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

/// <summary>Exposes the plans of the calendar; their delivery has its own routes.</summary>
[ApiController]
[Route("api/marketing/schedules")]
public sealed class SchedulesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] ScheduleFilterModel filter,
        [FromQuery] PageApiRequest page,
        CancellationToken ct)
    {
        var query = new ScheduleGetAllQuery
        {
            Filter = filter,
            Page = IndexedPaginationModel.Resolve(page, PagingConstants.DefaultPageSize),
        };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new ScheduleGetByIdQuery { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    /// <summary>Moves a plan nothing was sent for.</summary>
    [HttpPost("{id}/move")]
    [WritePermission(MarketingAccess.ApprovePermission)]
    public async Task<IActionResult> Move(string id, MoveScheduleInput input, CancellationToken ct)
    {
        var command = new ScheduleMoveCommand
        {
            Id = id,
            ExpectedScheduledAt = input.ExpectedScheduledAt,
            ScheduledAt = input.ScheduledAt,
        };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }
}
