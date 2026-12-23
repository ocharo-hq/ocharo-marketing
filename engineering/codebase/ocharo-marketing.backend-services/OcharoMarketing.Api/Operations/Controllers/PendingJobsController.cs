using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Application.Core.Queries;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Operations.Controllers;

/// <summary>Exposes the generation jobs that have not finished, for a desk that waits on them.</summary>
[ApiController]
[Route("api/marketing/workspace/pending-jobs")]
public sealed class PendingJobsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var result = await sender.SendAsync(new PendingJobGetAllQuery(), ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }
}
