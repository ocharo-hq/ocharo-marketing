using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog.Enums;
using OcharoBlog.Infrastructure.Blog;

namespace OcharoBlog.Tests.Unit;

public sealed class CatalogueFeedTests
{
    private const string Origin = "https://platform.example.test";
    private const string ReleaseId = "96470c94-bab0-4be0-9352-a88b849cf8af";

    [Theory]
    [InlineData("refused")]
    [InlineData("timeout")]
    [InlineData("unreachable")]
    [InlineData("not json")]
    [InlineData("no products")]
    [InlineData("unknown schema")]
    public async Task GetCatalogueAsync_ShouldReadUnavailable_WhenTheFeedCannotBeRead(string failure)
    {
        var handler = new FeedHandler { Answer = Failure(failure) };

        var snapshot = await Feed(handler).GetCatalogueAsync(CancellationToken.None);

        snapshot.Status.Should().Be(CatalogueReleaseStatus.Unavailable);
        snapshot.Products.Should().BeEmpty();
    }

    [Fact]
    public async Task GetCatalogueAsync_ShouldReadNotReleased_WhenTheFeedAnswers404()
    {
        var handler = new FeedHandler { Answer = FeedHandler.Status(HttpStatusCode.NotFound) };

        var snapshot = await Feed(handler).GetCatalogueAsync(CancellationToken.None);

        snapshot.Status.Should().Be(CatalogueReleaseStatus.NotReleased);
    }

    [Fact]
    public async Task GetCatalogueAsync_ShouldReadNotReleased_WhenTheReleaseIsWithdrawn()
    {
        var withdrawn = new { schemaVersion = 1, release = (object?)null, products = Array.Empty<object>() };
        var handler = new FeedHandler { Answer = FeedHandler.Json(withdrawn) };

        var snapshot = await Feed(handler).GetCatalogueAsync(CancellationToken.None);

        snapshot.Status.Should().Be(CatalogueReleaseStatus.NotReleased);
    }

    [Fact]
    public async Task GetCatalogueAsync_ShouldReadNotReleasedWithoutACall_WhenNoCatalogueIsConfigured()
    {
        var handler = new FeedHandler { Answer = Release(Piece("nimcha")) };

        var snapshot = await Feed(handler, origin: null).GetCatalogueAsync(CancellationToken.None);

        snapshot.Status.Should().Be(CatalogueReleaseStatus.NotReleased);
        handler.Calls.Should().Be(0);
    }

    [Fact]
    public async Task GetCatalogueAsync_ShouldThrow_WhenTheCallerCancels()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var feed = Feed(new FeedHandler { Answer = Release(Piece("nimcha")) });

        await FluentActions.Awaiting(() => feed.GetCatalogueAsync(cancelled.Token))
            .Should()
            .ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task GetCatalogueAsync_ShouldKeepTheOtherProducts_WhenSomeAreMalformedOrRepeated()
    {
        var handler = new FeedHandler
        {
            Answer = Release(
                Piece("nimcha"),
                new { id = "no-images", title = "No images" },
                new
                {
                    id = "text-price",
                    title = "Text price",
                    images = Array.Empty<object>(),
                    price = new { amount = "600000", currency = "UZS" },
                },
                "not a product",
                Piece("nimcha"),
                Piece("cape")),
        };

        var snapshot = await Feed(handler).GetCatalogueAsync(CancellationToken.None);

        snapshot.Status.Should().Be(CatalogueReleaseStatus.Available);
        snapshot.Products.Select(p => p.Id).Should().Equal("nimcha", "cape");
    }

    [Theory]
    [InlineData("""{"id":"\ud800","title":"Half a letter","images":[]}""")]
    [InlineData("""{"id":"coat","title":"\udc00 coat","images":[]}""")]
    [InlineData("""{"id":"coat\nforged line","title":"","images":[]}""")]
    [InlineData("""{"\ud800":1,"title":"No id","images":[]}""")]
    public async Task GetCatalogueAsync_ShouldLeaveOutOneProduct_WhenItsTextCannotBeRead(string broken)
    {
        var body = $$"""
            {"schemaVersion":1,"release":{"id":"{{ReleaseId}}"},"products":[
              {{broken}}, {"id":"nimcha","title":"Nimcha","images":[]}]}
            """;
        var handler = new FeedHandler
        {
            Answer = () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            },
        };
        var log = new FeedLog();

        var snapshot = await Feed(handler, log: log).GetCatalogueAsync(CancellationToken.None);

        snapshot.Status.Should().Be(CatalogueReleaseStatus.Available);
        snapshot.Products.Select(p => p.Id).Should().Equal("nimcha");
        log.Lines.Should().ContainSingle().Which.Should().Contain("skipped: 1 ").And.MatchRegex("such as (#0|coat)$");
    }

    [Fact]
    public async Task GetCatalogueAsync_ShouldAskTheFeedEachTime_WhenARecentReadIsHeld()
    {
        var handler = new FeedHandler { Answer = Release(Piece("nimcha")) };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var feed = Feed(handler, cache);

        await feed.GetCatalogueAsync(CancellationToken.None);
        await feed.GetCatalogueAsync(CancellationToken.None);

        handler.Calls.Should().Be(2);
    }

    [Fact]
    public async Task GetRecentCatalogueAsync_ShouldAskTheFeedOnceAMinute_WhenItAnswers()
    {
        var clock = new CacheClock();
        var handler = new FeedHandler { Answer = Release(Piece("nimcha")) };
        using var cache = new MemoryCache(new MemoryCacheOptions { Clock = clock });
        var feed = Feed(handler, cache);

        await feed.GetRecentCatalogueAsync("en", CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(59));
        var held = await feed.GetRecentCatalogueAsync("en", CancellationToken.None);
        var callsWhileHeld = handler.Calls;
        clock.Advance(TimeSpan.FromSeconds(2));
        await feed.GetRecentCatalogueAsync("en", CancellationToken.None);

        held.Products.Should().ContainSingle();
        callsWhileHeld.Should().Be(1);
        handler.Calls.Should().Be(2);
    }

    [Fact]
    public async Task GetRecentCatalogueAsync_ShouldAskAgainAfterTenSeconds_WhenTheReadFailed()
    {
        var clock = new CacheClock();
        var handler = new FeedHandler { Answer = FeedHandler.Status(HttpStatusCode.InternalServerError) };
        using var cache = new MemoryCache(new MemoryCacheOptions { Clock = clock });
        var feed = Feed(handler, cache);

        await feed.GetRecentCatalogueAsync("en", CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(9));
        await feed.GetRecentCatalogueAsync("en", CancellationToken.None);
        var callsWhileHeld = handler.Calls;
        handler.Answer = Release(Piece("nimcha"));
        clock.Advance(TimeSpan.FromSeconds(2));
        var recovered = await feed.GetRecentCatalogueAsync("en", CancellationToken.None);

        callsWhileHeld.Should().Be(1);
        recovered.Status.Should().Be(CatalogueReleaseStatus.Available);
    }

    [Fact]
    public async Task GetRecentCatalogueAsync_ShouldShowAWithdrawal_WhenAFreshReadFoundIt()
    {
        var handler = new FeedHandler { Answer = Release(Piece("nimcha")) };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var feed = Feed(handler, cache);

        await feed.GetRecentCatalogueAsync("en", CancellationToken.None);
        handler.Answer = FeedHandler.Status(HttpStatusCode.NotFound);
        await feed.GetCatalogueAsync(CancellationToken.None);
        var recent = await feed.GetRecentCatalogueAsync("en", CancellationToken.None);

        recent.Status.Should().Be(CatalogueReleaseStatus.NotReleased);
        recent.Products.Should().BeEmpty();
    }

    private static CatalogueFeed Feed(
        FeedHandler handler,
        IMemoryCache? cache = null,
        string? origin = Origin,
        ILogger<CatalogueFeed>? log = null)
    {
        var options = Options.Create(new BlogOptions { PlatformBaseUrl = origin, BrandSlug = "ocharo" });
        return new CatalogueFeed(
            new HttpClient(handler),
            options,
            log ?? NullLogger<CatalogueFeed>.Instance,
            cache);
    }

    private static object Piece(string id)
    {
        return new { id, title = $"Piece {id}", images = Array.Empty<object>() };
    }

    private static Func<HttpResponseMessage> Release(params object[] products)
    {
        return FeedHandler.Json(new { schemaVersion = 1, release = new { id = ReleaseId }, products });
    }

    private static Func<HttpResponseMessage> Failure(string failure)
    {
        return failure switch
        {
            "refused" => FeedHandler.Status(HttpStatusCode.InternalServerError),
            "timeout" => () => throw new TaskCanceledException("The feed took too long."),
            "unreachable" => () => throw new HttpRequestException("No route to the feed."),
            "not json" => FeedHandler.Status(HttpStatusCode.OK),
            "no products" => FeedHandler.Json(new { schemaVersion = 1, release = new { id = ReleaseId } }),
            "unknown schema" => FeedHandler.Json(new { schemaVersion = 2, products = Array.Empty<object>() }),
            _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, null),
        };
    }

    /// <summary>Keeps the lines the feed logs.</summary>
    private sealed class FeedLog : ILogger<CatalogueFeed>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));
    }
}
