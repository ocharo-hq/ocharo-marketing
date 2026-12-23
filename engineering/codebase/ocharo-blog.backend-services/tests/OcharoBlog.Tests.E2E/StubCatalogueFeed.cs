using System.Collections.Concurrent;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

/// <summary>Represents a catalogue whose release the test sets, and which records how pages read it.</summary>
internal sealed class StubCatalogueFeed(params CatalogueProduct[] products) : ICatalogueFeed
{
    private readonly ConcurrentQueue<string> fresh = new();
    private readonly ConcurrentQueue<string> recent = new();

    /// <summary>Gets a piece with no photograph.</summary>
    public static CatalogueProduct Nimcha { get; } =
        new("nimcha", "Nimcha", "Vest", "Adras", null, null, null, "nimcha", "A light layer.", "Vest");

    /// <summary>Gets or sets what a read of the release answers.</summary>
    public CatalogueSnapshot Snapshot { get; set; } = new(products, AvailableLocales: ["en"]);

    /// <summary>Gets the languages of the reads that ask the release afresh.</summary>
    public IReadOnlyCollection<string> FreshReads => fresh.ToArray();

    /// <summary>Gets the languages of the reads that take the release of the last minute.</summary>
    public IReadOnlyCollection<string> RecentReads => recent.ToArray();

    /// <inheritdoc />
    public Task<IReadOnlyList<CatalogueProduct>> GetProductsAsync(CancellationToken ct)
    {
        return Task.FromResult(Snapshot.Products);
    }

    /// <inheritdoc />
    public Task<CatalogueSnapshot> GetCatalogueAsync(CancellationToken ct, string locale = "en")
    {
        fresh.Enqueue(locale);
        return Task.FromResult(Snapshot);
    }

    /// <inheritdoc />
    public Task<CatalogueSnapshot> GetRecentCatalogueAsync(string locale, CancellationToken ct)
    {
        recent.Enqueue(locale);
        return Task.FromResult(Snapshot);
    }

    /// <inheritdoc />
    public Task<byte[]?> DownloadAsync(string url, CancellationToken ct)
    {
        return Task.FromResult<byte[]?>(null);
    }
}
