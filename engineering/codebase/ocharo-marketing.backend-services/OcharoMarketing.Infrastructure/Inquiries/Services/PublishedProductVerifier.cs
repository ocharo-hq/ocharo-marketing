using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Inquiries.Enums;
using OcharoMarketing.Application.Inquiries.Services;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Models;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Inquiries.Models;

namespace OcharoMarketing.Infrastructure.Inquiries.Services;

/// <summary>Integrates Ocharo Catalogue's public feed as the answer to whether a piece is published.</summary>
/// <remarks>A feed that cannot be read whole answers unknown for a piece it lacks, never not published.</remarks>
public sealed partial class PublishedProductVerifier(
    HttpClient http,
    MarketingOptions marketing,
    TimeProvider time,
    ILogger<PublishedProductVerifier> logger,
    IMemoryCache? cache = null) : IPublishedProductVerifier
{
    private const string CacheKey = "marketing.catalogue-listing";

    /// <summary>How long one read confirms the pieces it lists.</summary>
    private static readonly TimeSpan ConfirmationLifetime = TimeSpan.FromSeconds(60);

    /// <summary>How long one read answers for a piece it lacks; short, as the piece may have just come out.</summary>
    private static readonly TimeSpan AbsenceLifetime = TimeSpan.FromSeconds(10);

    /// <summary>Lets one read at a time through, for every caller waiting on it.</summary>
    private static readonly SemaphoreSlim Reading = new(1, 1);

    private readonly CatalogueFeedClient _catalogue = new(http, marketing);

    /// <inheritdoc />
    public async Task<ProductPublicationStatus> VerifyAsync(string productId, CancellationToken ct)
    {
        if (cache is null) return StatusOf(await ReadAsync(), productId);
        if (Recall(cache, productId) is { } known) return known;

        await Reading.WaitAsync(ct);
        try
        {
            if (Recall(cache, productId) is { } read) return read;

            var listing = await ReadAsync();
            cache.Set(CacheKey, new ReadCatalogueListingModel(listing, time.GetUtcNow()), ConfirmationLifetime);
            return StatusOf(listing, productId);
        }
        finally
        {
            Reading.Release();
        }
    }

    /// <summary>Answers from the last read; null when only a new one can.</summary>
    private ProductPublicationStatus? Recall(IMemoryCache memory, string productId)
    {
        if (memory.Get<ReadCatalogueListingModel>(CacheKey) is not { } last) return null;

        var status = StatusOf(last.Listing, productId);
        var lifetime = status == ProductPublicationStatus.Published ? ConfirmationLifetime : AbsenceLifetime;
        return time.GetUtcNow() - last.ReadAt < lifetime ? status : null;
    }

    private async Task<CatalogueListingModel> ReadAsync()
    {
        // The client's timeout bounds the read; a visitor who leaves must not cancel it for the others.
        var listing = await _catalogue.ReadListingAsync(CancellationToken.None);
        if (listing.Gap is { } gap) LogListingIncomplete(gap);
        return listing;
    }

    private static ProductPublicationStatus StatusOf(CatalogueListingModel listing, string productId)
    {
        if (listing.ProductIds.Contains(productId)) return ProductPublicationStatus.Published;
        return listing.IsComplete ? ProductPublicationStatus.NotPublished : ProductPublicationStatus.Unknown;
    }

    [LoggerMessage(EventId = 2201, Level = LogLevel.Warning,
        Message = "Catalogue listing incomplete ({Reason}); enquiries about a piece it lacks are saved unverified")]
    private partial void LogListingIncomplete(string reason);
}
