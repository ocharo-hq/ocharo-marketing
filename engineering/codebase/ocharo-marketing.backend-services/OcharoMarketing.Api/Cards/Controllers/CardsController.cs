using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Api.Cards.Extensions;
using OcharoMarketing.Api.Cards.Models;
using OcharoMarketing.Application.Cards.Queries;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Cards.Controllers;

/// <summary>Exposes card previews, queued card renders, the PDF atlas of renders and the renderer's status.</summary>
[ApiController]
[Route("api/marketing")]
public sealed class CardsController(ISender sender) : ControllerBase
{
    [HttpGet("cards/renderer")]
    public async Task<IActionResult> Renderer(CancellationToken ct)
    {
        var result = await sender.SendAsync(new CardRendererStatusGetQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("cards/preview")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Preview(ComposeCardApiRequest input, CancellationToken ct)
    {
        var query = input.ToQuery();

        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("cards/render")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Render(ComposeCardApiRequest input, CancellationToken ct)
    {
        var command = input.ToCommand(
            MarketingCaller.Operation(HttpContext, input.OperationId), MarketingCaller.Requester(HttpContext));

        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("atlas/export")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> Atlas(AtlasInput input, CancellationToken ct)
    {
        var result = await sender.SendAsync(new CardAtlasGetQuery { AssetIds = input.AssetIds }, ct);

        return result.Match<IActionResult>(
            ok => File(ok.Data, "application/pdf", "ocharo-post-atlas.pdf"),
            fail => this.ToProblem(fail.Error));
    }
}
