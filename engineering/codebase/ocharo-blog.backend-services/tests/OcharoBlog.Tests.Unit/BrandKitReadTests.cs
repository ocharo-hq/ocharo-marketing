using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoBlog.Infrastructure.Blog;

namespace OcharoBlog.Tests.Unit;

public sealed class BrandKitReadTests
{
    [Fact]
    public async Task GetAsync_ShouldThrow_WhenTheCallerCancels()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var kit = Kit(new FeedHandler { Answer = Published() }, cache);

        await FluentActions.Awaiting(() => kit.GetAsync(cancelled.Token))
            .Should()
            .ThrowAsync<OperationCanceledException>();
        (await kit.GetAsync(CancellationToken.None)).Should().NotBeNull();
    }

    [Fact]
    public async Task GetAsync_ShouldReturnNull_WhenBrandTimesOut()
    {
        var handler = new FeedHandler { Answer = () => throw new TaskCanceledException("Brand took too long.") };
        using var cache = new MemoryCache(new MemoryCacheOptions());

        (await Kit(handler, cache).GetAsync(CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_ShouldAskBrandOnceAMinute_WhenItAnswers()
    {
        var clock = new CacheClock();
        var handler = new FeedHandler { Answer = Published() };
        using var cache = new MemoryCache(new MemoryCacheOptions { Clock = clock });
        var kit = Kit(handler, cache);

        await kit.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(59));
        var held = await kit.GetAsync(CancellationToken.None);
        var callsWhileHeld = handler.Calls;
        clock.Advance(TimeSpan.FromSeconds(2));
        await kit.GetAsync(CancellationToken.None);

        (held?.Release).Should().Be(3);
        callsWhileHeld.Should().Be(1);
        handler.Calls.Should().Be(2);
    }

    [Fact]
    public async Task GetAsync_ShouldAskAgainAfterTenSeconds_WhenTheReadFailed()
    {
        var clock = new CacheClock();
        var handler = new FeedHandler { Answer = FeedHandler.Status(HttpStatusCode.InternalServerError) };
        using var cache = new MemoryCache(new MemoryCacheOptions { Clock = clock });
        var kit = Kit(handler, cache);

        await kit.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(9));
        await kit.GetAsync(CancellationToken.None);
        var callsWhileHeld = handler.Calls;
        handler.Answer = Published();
        clock.Advance(TimeSpan.FromSeconds(2));
        var recovered = await kit.GetAsync(CancellationToken.None);

        callsWhileHeld.Should().Be(1);
        (recovered?.Release).Should().Be(3);
    }

    private static BrandKit Kit(FeedHandler handler, IMemoryCache cache)
    {
        var options = Options.Create(new BlogOptions { BrandBaseUrl = "https://brand.example.test" });
        return new BrandKit(new HttpClient(handler), options, NullLogger<BrandKit>.Instance, cache);
    }

    private static Func<HttpResponseMessage> Published()
    {
        return FeedHandler.Json(new { release = 3, links = Array.Empty<object>(), logos = new { } });
    }
}
