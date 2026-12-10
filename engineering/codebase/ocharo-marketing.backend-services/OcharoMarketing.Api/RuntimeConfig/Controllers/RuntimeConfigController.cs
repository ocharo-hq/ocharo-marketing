using OcharoMarketing.Application.RuntimeConfig.Queries;
using WoW.Two.Sdk.Beta.Be.Mediator;
using WoW.Two.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Api.RuntimeConfig.Models;

namespace OcharoMarketing.Api.RuntimeConfig.Controllers;

/// <summary>Exposes public runtime settings over HTTP.</summary>
[ApiController]
[Route("api/runtime-config")]
public sealed class RuntimeConfigController(ISender sender) : ControllerBase
{
    /// <summary>Gets the public runtime settings.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<OcharoRuntimeConfig>> Get(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await sender.SendAsync(new GetRuntimeConfigQuery(), cancellationToken);

        return result.Match<ActionResult<OcharoRuntimeConfig>>(
            success => Ok(new OcharoRuntimeConfig
        {
            DeskUrl = success.Data.DeskUrl,
            CatalogueUrl = success.Data.CatalogueUrl,
            StudioUrl = success.Data.StudioUrl,
            MarketingUrl = success.Data.MarketingUrl,
            EditorialUrl = success.Data.EditorialUrl,
            BrandUrl = success.Data.BrandUrl,
            EventsUrl = success.Data.EventsUrl,
            AtlasUrl = success.Data.AtlasUrl,
            WearUrl = success.Data.WearUrl,
            BlogUrl = success.Data.BlogUrl,
        }),
            failure => this.ToProblem(failure.Error));
    }
}
