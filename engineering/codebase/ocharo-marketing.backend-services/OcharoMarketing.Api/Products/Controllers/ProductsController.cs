using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Application.Products.Queries;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Products.Controllers;

/// <summary>Exposes the products posts are made from.</summary>
[ApiController]
[Route("api/marketing/products")]
public sealed class ProductsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] ProductFilterModel filter,
        [FromQuery] PageApiRequest page,
        CancellationToken ct)
    {
        var query = new ProductGetAllQuery
        {
            Filter = filter,
            Page = IndexedPaginationModel.Resolve(page, PagingConstants.DefaultPageSize),
        };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }
}
