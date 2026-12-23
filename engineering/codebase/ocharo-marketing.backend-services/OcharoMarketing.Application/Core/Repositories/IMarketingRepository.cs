using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Products.Models;

namespace OcharoMarketing.Application.Core.Repositories;

/// <summary>Accesses the brand, and the bounded reads the workspace view is made of.</summary>
public interface IMarketingRepository
{
    Task<BrandModel> GetBrandAsync(CancellationToken cancellationToken);

    /// <summary>Saves the brand and the shipped products not stored yet; stored ones stay as they are.</summary>
    Task SeedAsync(BrandModel brand, IReadOnlyList<ProductModel> products, CancellationToken cancellationToken);

    /// <summary>Takes over what an earlier image left behind, its cancelled plans' deliveries included.</summary>
    /// <returns>How many enquiries it took over.</returns>
    Task<int> AdoptEarlierRowsAsync(CancellationToken cancellationToken);

    /// <summary>Counts the records of each kind.</summary>
    Task<WorkspaceTotalsModel> CountAsync(CancellationToken cancellationToken);

    /// <summary>Lists every waiting or running generation job, oldest first.</summary>
    Task<IReadOnlyList<PendingJobModel>> GetPendingJobsAsync(CancellationToken cancellationToken);

    /// <summary>Lists the newest generation jobs with every waiting or running one, newest first.</summary>
    Task<IReadOnlyList<GenerationJobModel>> GetLatestJobsAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Lists the publication operations of the named plans, latest due first.</summary>
    Task<IReadOnlyList<PublicationOperationModel>> GetOperationsAsync(
        IReadOnlyCollection<string> scheduleIds,
        CancellationToken cancellationToken);
}
