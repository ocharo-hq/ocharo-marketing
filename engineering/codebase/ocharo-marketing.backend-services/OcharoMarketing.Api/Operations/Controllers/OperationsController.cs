using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Application.Operations.Commands;
using OcharoMarketing.Application.Operations.Models;
using OcharoMarketing.Application.Operations.Queries;
using OcharoMarketing.Domain.Core.Enums;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Operations.Controllers;

/// <summary>Local channel planning and observed results; these routes never publish posts or read providers.</summary>
[ApiController]
[Route("api/marketing/operations")]
public sealed class OperationsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Overview(CancellationToken ct)
    {
        var result = await sender.SendAsync(new OperationsOverviewGetQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    /// <summary>Lists the saved metrics of the plans that went out, in one read; providers are not asked.</summary>
    [HttpGet("metrics")]
    public async Task<IActionResult> Metrics(CancellationToken ct)
    {
        var result = await sender.SendAsync(new MetricCacheGetAllQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpGet("channels")]
    public async Task<IActionResult> Channels(CancellationToken ct)
    {
        var result = await sender.SendAsync(new ChannelStrategyGetAllQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPut("channels/{channel}")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Save(
        ChannelType channel,
        ChannelStrategyModel input,
        CancellationToken ct)
    {
        var result = await sender.SendAsync(new ChannelStrategySaveCommand { Channel = channel, Input = input }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("observations")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Observe(EngagementInput input, CancellationToken ct)
    {
        var actor = MarketingCaller.UserId(HttpContext) ?? "local-operator";
        var result = await sender.SendAsync(new EngagementRecordCommand { Input = input, Actor = actor }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }
}
