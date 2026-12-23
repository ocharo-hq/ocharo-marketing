using System.Security.Cryptography;
using System.Text.Json;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Dtos;
using OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue.Models;
using OcharoMarketing.Infrastructure.Core;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoMarketing.Infrastructure.Automation.Integrations.Catalogue;

/// <summary>Connects to Ocharo Catalogue's public API for its product feed and images.</summary>
internal sealed class CatalogueFeedClient(HttpClient http, MarketingOptions options)
{
    /// <summary>The largest feed Marketing reads, in bytes.</summary>
    private const int MaximumFeedBytes = 32 * 1024 * 1024;

    private const string FeedPath = "/api/public/catalogue";

    /// <summary>Reads the products published in one language.</summary>
    /// <param name="locale">The language.</param>
    /// <param name="ct">Token to cancel the read.</param>
    public async Task<Result<CatalogueFeedModel>> ReadAsync(LocaleType locale, CancellationToken ct)
    {
        var origin = options.CatalogueBaseUrl?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(origin))
            return Result<CatalogueFeedModel>.Fail(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.NotConfigured,
                    "The catalogue address is not set (Marketing:CatalogueBaseUrl)."));

        try
        {
            var feed = await ReadBytesAsync(
                new Uri($"{origin}{FeedPath}?locale={locale.ToText()}"),
                MaximumFeedBytes,
                ct);
            return Result<CatalogueFeedModel>.Ok(CatalogueFeedParser.Parse(feed));
        }
        catch (Exception exception) when (!ct.IsCancellationRequested && IsReadFailure(exception))
        {
            return Result<CatalogueFeedModel>.Fail(
                MarketingErrors.Refused(
                    $"Ocharo Catalogue could not be read at {origin} ({Reason(exception)}). Check that it runs."));
        }
    }

    /// <summary>Reads which products are published in any language Marketing writes in.</summary>
    /// <param name="ct">Token to cancel the read.</param>
    public async Task<CatalogueListingModel> ReadListingAsync(CancellationToken ct)
    {
        var feeds = await Task.WhenAll(Enum.GetValues<LocaleType>().Select(locale => ReadAsync(locale, ct)));
        var ids = new HashSet<string>(StringComparer.Ordinal);
        string? gap = null;
        var isWithdrawn = true;
        foreach (var answer in feeds)
        {
            if (answer.IsFailure(out var error, out var feed))
            {
                gap ??= error.Message;
                continue;
            }

            isWithdrawn &= feed.IsWithdrawn;
            ids.UnionWith(feed.Items.Select(item => item.ProductId).OfType<string>());
            if (feed.Items.Any(item => item.ProductId is null)) gap ??= "The catalogue listed a product without an id.";
        }

        // A catalogue that lists nothing is taken for an outage, unless it says that its release was withdrawn.
        if (ids.Count == 0 && !isWithdrawn) gap ??= "The catalogue listed no products.";
        return new CatalogueListingModel { ProductIds = ids, Gap = gap };
    }

    /// <summary>Downloads an image from the catalogue's own origin, checked against its SHA-256.</summary>
    /// <param name="image">The image, as the feed carries it.</param>
    /// <param name="ct">Token to cancel the download.</param>
    public async Task<Result<byte[]>> DownloadAsync(CatalogueImageDto image, CancellationToken ct)
    {
        var origin = new Uri($"{options.CatalogueBaseUrl?.TrimEnd('/')}/");
        if (!Uri.TryCreate(origin, image.Url, out var address)
            || address.GetLeftPart(UriPartial.Authority) != origin.GetLeftPart(UriPartial.Authority))
            return Result<byte[]>.Fail(MarketingErrors.Refused("The image is not on the catalogue's own address."));

        try
        {
            var bytes = await ReadBytesAsync(address, options.MaximumAssetBytes, ct);
            return string.Equals(
                Convert.ToHexStringLower(SHA256.HashData(bytes)),
                image.Sha256,
                StringComparison.OrdinalIgnoreCase)
                ? Result<byte[]>.Ok(bytes)
                : Result<byte[]>.Fail(MarketingErrors.Refused("The image differs from the one the catalogue names."));
        }
        catch (Exception exception) when (!ct.IsCancellationRequested && IsReadFailure(exception))
        {
            return Result<byte[]>.Fail(
                MarketingErrors.Refused($"The image could not be downloaded ({Reason(exception)})."));
        }
    }

    private async Task<byte[]> ReadBytesAsync(Uri address, long maximumBytes, CancellationToken ct)
    {
        // The client's own timeout ends at the headers; this budget covers the body too.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(http.Timeout);
        using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, budget.Token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(Math.Min(maximumBytes, Array.MaxLength), budget.Token);
        return await response.Content.ReadAsByteArrayAsync(budget.Token);
    }

    private static bool IsReadFailure(Exception exception)
    {
        return exception is HttpRequestException or OperationCanceledException or IOException or JsonException;
    }

    /// <summary>Names a failure's kind for people, without the exception's own text.</summary>
    private static string Reason(Exception exception) => exception switch
    {
        HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
        HttpRequestException { HttpRequestError: HttpRequestError.ConfigurationLimitExceeded } => "too large",
        OperationCanceledException => "timed out",
        JsonException => "unreadable answer",
        _ => "no connection",
    };
}
