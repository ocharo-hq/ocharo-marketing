using System.Text.Json;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Infrastructure.Products.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Posts.CommandHandlers;

/// <summary>Handles <see cref="CreativeImportCommand"/>: a repeated export answers with its first draft.</summary>
internal sealed class CreativeImportCommandHandler(
    IPostRepository posts,
    IProductRepository products,
    IAssetService assets,
    ICardRenderingService cards,
    TimeProvider time)
    : ICommandHandler<CreativeImportCommand, AppResult<CreativeImportModel>>
{
    private const string UnnamedDesign = "Studio look";

    /// <inheritdoc />
    public async ValueTask<AppResult<CreativeImportModel>> HandleAsync(
        CreativeImportCommand request,
        CancellationToken ct)
    {
        if (request.Manifest.Length is <= 0 or > 1_000_000 || request.Image.Length is < 8 or > 5_242_880)
            return Fail(MarketingErrors.Invalid("Choose the Studio review JSON and a PNG under 5 MiB."));
        if (StudioManifest.TryRead(request.Manifest, request.Image) is not { } manifest)
            return Fail(MarketingErrors.Invalid("The Studio review manifest is invalid or does not match its image."));

        var fingerprint = StudioManifest.Hash(request.Manifest);
        if (await posts.FindImportReceiptAsync(manifest.ExportId, ct) is { } stored)
            return await ReuseAsync(manifest.ExportId, stored, fingerprint, request.ProductId, ct);

        var product = await products.FindProductAsync(request.ProductId, ct);
        if (product is null)
        {
            return Fail(MarketingErrors.NotFound(
                "Choose an existing product as context. Studio cannot create product facts."));
        }

        ProductRules.RequireListed(product);
        if (await IsForAnotherProductAsync(manifest.ExportId, product.Id, ct)) return Fail(OtherContent());

        var asset = await assets.SaveAsync(
            request.Image,
            manifest.FileName,
            $"Creative visualization; Studio author submitted for review. Export {manifest.ExportId}; look "
                + $"{manifest.LookId}; image sha256 {StudioManifest.Hash(request.Image)}. Product facts and "
                + "publication rights need independent review.",
            "generated",
            ct,
            "studio-" + manifest.ExportId);
        var now = time.GetUtcNow();
        var draft = Describe(manifest, product.Id, asset.Id, now);
        var receipt = JsonSerializer.Serialize(
            new
            {
                manifestSha256 = fingerprint,
                productId = product.Id,
                receivingOrganization = request.OrganizationId,
                receivingUser = request.UserId,
                receivedAt = now,
                manifest = manifest.Document,
            });
        if (await posts.ImportDraftAsync(draft, receipt, ct))
            return AppResult<CreativeImportModel>.Ok(new CreativeImportModel(draft, false));

        // A parallel import of the same export, or one cut off before its receipt, holds the first draft.
        var first = await posts.FindImportReceiptAsync(manifest.ExportId, ct) ?? receipt;
        return await ReuseAsync(manifest.ExportId, first, fingerprint, product.Id, ct);
    }

    /// <summary>Answers with the draft an export became first; refuses other content under the same export.</summary>
    private async Task<AppResult<CreativeImportModel>> ReuseAsync(
        string exportId,
        string receiptJson,
        string fingerprint,
        string productId,
        CancellationToken ct)
    {
        using var receipt = JsonDocument.Parse(receiptJson);
        if (receipt.RootElement.GetProperty("manifestSha256").GetString() != fingerprint
            || receipt.RootElement.GetProperty("productId").GetString() != productId)
            return Fail(OtherContent());

        var first = await posts.FindDraftAsync(exportId, ct);
        return AppResult<CreativeImportModel>.Ok(new CreativeImportModel(first, true));
    }

    /// <summary>Tells whether an import cut off before its receipt made its draft for another product.</summary>
    private async Task<bool> IsForAnotherProductAsync(string exportId, string productId, CancellationToken ct)
    {
        return await posts.FindRevisionAsync(exportId, 1, ct) is { } unfinished && unfinished.ProductId != productId;
    }

    private DraftModel Describe(StudioManifest manifest, string productId, string assetId, DateTimeOffset now)
    {
        var name = string.IsNullOrWhiteSpace(manifest.DesignName) ? UnnamedDesign : manifest.DesignName;
        return new DraftModel(
            manifest.ExportId,
            DraftTitles.Cut("Studio review · " + name),
            productId,
            cards.GetPresets().First().Id,
            LocaleType.En,
            "Creative visualization — design concept for review. Confirm product details before publication.",
            [ChannelType.Instagram],
            [assetId],
            1,
            null,
            DraftStatus.Draft,
            now,
            now);
    }

    private static AppError OtherContent()
    {
        return MarketingErrors.Conflict(
            ConflictReasonConstants.OperationReused,
            "This export was already imported with different content or product context.");
    }

    private static AppResult<CreativeImportModel> Fail(AppError error)
    {
        return AppResult<CreativeImportModel>.Fail(error);
    }
}
