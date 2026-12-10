using OcharoBlog.Application.RuntimeConfig.Queries;
using WoW.Two.Sdk.Beta.Be.Mediator;
using WoW.Two.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace OcharoBlog.Api.RuntimeConfig.Controllers;

/// <summary>Exposes public runtime settings over HTTP.</summary>
[ApiController]
[Route("api/runtime-config")]
public sealed class RuntimeConfigController(ISender sender) : ControllerBase
{
    /// <summary>Gets the public runtime settings.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<JsonObject>> Get(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await sender.SendAsync(new GetRuntimeConfigQuery(), cancellationToken);

        return result.Match<ActionResult<JsonObject>>(
            success => Ok(new JsonObject(success.Data.Select(item => KeyValuePair.Create(item.Key, (JsonNode?)item.Value)))),
            failure => this.ToProblem(failure.Error));
    }
}
