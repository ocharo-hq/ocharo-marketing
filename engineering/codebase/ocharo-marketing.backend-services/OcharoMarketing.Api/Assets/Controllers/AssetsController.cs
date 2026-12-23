using Microsoft.AspNetCore.Mvc;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Api.Assets.Filters;
using OcharoMarketing.Application.Assets.Commands;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Queries;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Extensions;

namespace OcharoMarketing.Api.Assets.Controllers;

/// <summary>Exposes marketing assets: their bytes, previews, uploads and archive.</summary>
[ApiController]
[Route("api/marketing")]
public sealed class AssetsController(ISender sender) : ControllerBase
{
    [HttpGet("assets")]
    public async Task<IActionResult> GetAssets(
        [FromQuery] AssetFilterModel filter,
        [FromQuery] PageApiRequest page,
        CancellationToken ct)
    {
        var query = new AssetGetAllQuery
        {
            Filter = filter,
            Page = IndexedPaginationModel.Resolve(page, PagingConstants.DefaultPageSize),
        };
        var result = await sender.SendAsync(query, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    /// <summary>Serves an asset to a member: a redirect to a short-lived Files link, or the local bytes.</summary>
    [HttpGet("assets/{id}")]
    public async Task<IActionResult> GetAsset(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new AssetGetQuery { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => ok.Data.Location is { } location
                ? Redirect(location.AbsoluteUri)
                : File(ok.Data.Bytes!, ok.Data.Asset.ContentType, enableRangeProcessing: false),
            fail => this.ToProblem(fail.Error));
    }

    /// <summary>Serves the small WebP of an asset, to whoever may open the asset itself.</summary>
    [HttpGet("assets/{id}/preview")]
    public async Task<IActionResult> GetPreview(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new AssetPreviewGetQuery { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => File(ok.Data.Bytes, ok.Data.ContentType),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("assets/{id}/archive")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> ArchiveAsset(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new AssetArchiveCommand { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("assets/{id}/restore")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> RestoreAsset(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new AssetRestoreCommand { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }

    [HttpDelete("assets/{id}")]
    [WritePermission(MarketingAccess.EditPermission)]
    public async Task<IActionResult> DeleteAsset(string id, CancellationToken ct)
    {
        var result = await sender.SendAsync(new AssetDeleteCommand { Id = id }, ct);

        return result.Match<IActionResult>(
            ok => NoContent(),
            fail => this.ToProblem(fail.Error));
    }

    [HttpPost("assets")]
    [WritePermission(MarketingAccess.EditPermission)]
    [TypeFilter<AssetUploadLimitFilter>]
    public async Task<IActionResult> UploadAsset(
        IFormFile file,
        [FromForm] Guid operationId,
        [FromForm] string provenance,
        [FromForm] string role = "reference",
        CancellationToken ct = default)
    {
        var operation = MarketingCaller.Operation(HttpContext, operationId);
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var command = new AssetSaveCommand
        {
            Bytes = buffer.ToArray(),
            FileName = file.FileName,
            Provenance = provenance,
            Role = role,
            WriteOperation = operation,
        };
        var result = await sender.SendAsync(command, ct);

        return result.Match<IActionResult>(
            ok => Ok(ok.Data),
            fail => this.ToProblem(fail.Error));
    }
}
