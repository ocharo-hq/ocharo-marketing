using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Core.Queries;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Operations.Constants;
using OcharoMarketing.Application.Operations.Repositories;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Core.Constants;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Infrastructure.Deliveries.Services;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Core.QueryHandlers;

/// <summary>Handles <see cref="WorkspaceGetQuery"/>: reads the latest records and all they name.</summary>
/// <remarks>The caps of <see cref="WorkspaceConstants"/> keep the answer from growing with every post.</remarks>
internal sealed class WorkspaceGetQueryHandler(
    IMarketingRepository repository,
    IProductRepository products,
    IAssetRepository assets,
    IPostRepository posts,
    IOperationsRepository operations,
    ICardRenderingService cards,
    PublicationService publication)
    : IQueryHandler<WorkspaceGetQuery, AppResult<WorkspaceModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<WorkspaceModel>> HandleAsync(WorkspaceGetQuery request, CancellationToken ct)
    {
        var brand = await repository.GetBrandAsync(ct);
        var storedProducts = await products.GetProductsAsync(ct);
        var schedules = await posts.GetLatestSchedulesAsync(WorkspaceConstants.MaximumSchedules, ct);
        var planned = schedules.Select(x => x.DraftId).Distinct().ToArray();
        var drafts = await posts.GetLatestDraftsAsync(WorkspaceConstants.MaximumDrafts, planned, ct);
        var generationJobs = await repository.GetLatestJobsAsync(WorkspaceConstants.MaximumJobs, ct);
        var named = ImagesOf(storedProducts, drafts, generationJobs);
        var storedAssets = await assets.GetLatestAssetsAsync(WorkspaceConstants.MaximumAssets, named, ct);
        var deliveries = await repository.GetOperationsAsync(schedules.Select(x => x.Id).ToArray(), ct);
        var connections = await publication.ConnectionsAsync(ct);
        var metrics = await CachedMetricsAsync(ct);
        var totals = await repository.CountAsync(ct);
        var workspace = new WorkspaceModel(
            brand,
            storedProducts,
            storedAssets,
            cards.GetPresets(),
            drafts,
            schedules,
            connections,
            generationJobs,
            deliveries,
            publication.Settings,
            metrics,
            totals,
            CoverageOf(drafts, schedules));

        return AppResult<WorkspaceModel>.Ok(workspace);
    }

    /// <summary>Reads where a full list was cut; other rows of that very instant may be missing.</summary>
    private static WorkspaceCoverageModel CoverageOf(
        IReadOnlyList<DraftModel> drafts,
        IReadOnlyList<ScheduleModel> schedules)
    {
        return new WorkspaceCoverageModel
        {
            // The latest drafts lead the list; those only a listed plan names follow them.
            DraftsUpdatedAfter = drafts.Count < WorkspaceConstants.MaximumDrafts
                ? null
                : drafts[WorkspaceConstants.MaximumDrafts - 1].UpdatedAt,
            SchedulesAfter = schedules.Count < WorkspaceConstants.MaximumSchedules ? null : schedules[0].ScheduledAt,
        };
    }

    /// <summary>Names every image the listed products, drafts and jobs show.</summary>
    private static string[] ImagesOf(
        IReadOnlyList<ProductModel> products,
        IReadOnlyList<DraftModel> drafts,
        IReadOnlyList<GenerationJobModel> jobs)
    {
        return products.SelectMany(x => x.AssetIds.Append(x.HeroAssetId))
            .Concat(drafts.SelectMany(x => x.MediaIds))
            .Concat(drafts.Select(x => x.Composition?.FabricAssetId).OfType<string>())
            .Concat(jobs.SelectMany(x => x.OutputAssetIds))
            .Distinct()
            .ToArray();
    }

    private async Task<IReadOnlyList<MetricModel>> CachedMetricsAsync(CancellationToken ct)
    {
        var cached = await operations.GetMetricsAsync(OverviewConstants.MaximumMetricPlans, 0, ct);
        var observed = cached.SelectMany(x => x.Observations).ToArray();
        var metrics = observed.Select(x => new MetricModel(
            x.Provider,
            x.Name,
            x.Value,
            x.Availability,
            x.ObservedAt,
            x.Reason ?? "Cached provider observation; loading this workspace does not refresh it.",
            x.ScheduleId,
            x.ReceiptId,
            x.Scope,
            x.Aggregation)).ToList();
        foreach (var channel in ChannelConstants.Posting)
        {
            if (!observed.Any(x => x.Provider == channel.ToText()))
            {
                metrics.Add(new(
                    channel.ToText(),
                    channel == ChannelType.Whatsapp ? "Delivery" : "Engagement",
                    null,
                    channel == ChannelType.Telegram ? "not_supported" : "unavailable",
                    null,
                    "No observed metric is cached. A plan or publication receipt is not engagement evidence."));
            }
        }

        return metrics;
    }
}
