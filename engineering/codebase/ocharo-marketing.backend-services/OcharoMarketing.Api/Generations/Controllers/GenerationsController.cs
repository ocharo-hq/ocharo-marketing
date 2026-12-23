using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Api.Generations.Extensions;
using OcharoMarketing.Api.Generations.Models;
using OcharoMarketing.Application.Generations.Commands;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Generations.Controllers;

/// <summary>Exposes text assistance and image generation jobs.</summary>
[ApiController]
[Route("api/marketing")]
public sealed class GenerationsController(ISender sender) : ControllerBase
{
    [HttpPost("assist/text")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Assist(AssistanceInput input, CancellationToken ct)
    {
        var command = new TextAssistCommand
        {
            Prompt = input.Prompt,
            Operation = input.Operation,
            Locale = input.Locale,
            WriteOperation = MarketingCaller.Operation(HttpContext, input.OperationId),
        };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("generation-jobs")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Generate(QueueImageGenerationApiRequest input, CancellationToken ct)
    {
        var command = input.ToCommand(
            MarketingCaller.Operation(HttpContext, input.OperationId), MarketingCaller.Requester(HttpContext));

        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }
}
