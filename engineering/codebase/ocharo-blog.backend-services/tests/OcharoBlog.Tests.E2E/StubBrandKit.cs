using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

/// <summary>Represents a Brand service that publishes one kit and counts how often pages ask for it.</summary>
/// <param name="kit">The published kit; none while Brand is unreachable.</param>
/// <param name="logo">The bytes of the kit's logo.</param>
internal sealed class StubBrandKit(BrandSnapshot? kit = null, byte[]? logo = null) : IBrandKit
{
    private int reads;
    private int downloads;

    /// <summary>Gets how often the kit was read.</summary>
    public int Reads => reads;

    /// <summary>Gets how often the logo was downloaded.</summary>
    public int Downloads => downloads;

    /// <inheritdoc />
    public Task<BrandSnapshot?> GetAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref reads);
        return Task.FromResult(kit);
    }

    /// <inheritdoc />
    public Task<byte[]?> DownloadAsync(string url, CancellationToken ct)
    {
        Interlocked.Increment(ref downloads);
        return Task.FromResult(logo);
    }
}
