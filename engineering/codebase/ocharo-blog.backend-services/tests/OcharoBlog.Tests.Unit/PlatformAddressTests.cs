using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog.Enums;
using OcharoBlog.Infrastructure.Blog;

namespace OcharoBlog.Tests.Unit;

public sealed class PlatformAddressTests
{
    private const string Pilot = "https://pilot.example.test";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Catalogue_ShouldReadThePilotFeed_WhenThePlatformAddressIsBlank(string? platform)
    {
        var asked = new List<Uri>();
        var feed = new CatalogueFeed(
            new HttpClient(new AddressRecorder(asked)),
            Options.Create(new BlogOptions { PlatformBaseUrl = platform, CatalogueBaseUrl = Pilot }),
            NullLogger<CatalogueFeed>.Instance);

        await feed.GetCatalogueAsync(CancellationToken.None);
        await feed.DownloadAsync(Pilot + "/media/nimcha.webp", CancellationToken.None);

        asked.Should().HaveCount(2).And.OnlyContain(address => address.Host == "pilot.example.test");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Brand_ShouldReadThePilotKit_WhenThePlatformAddressIsBlank(string? platform)
    {
        var asked = new List<Uri>();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var kit = new BrandKit(
            new HttpClient(new AddressRecorder(asked)),
            Options.Create(new BlogOptions { PlatformBaseUrl = platform, BrandBaseUrl = Pilot }),
            NullLogger<BrandKit>.Instance,
            cache);

        await kit.GetAsync(CancellationToken.None);
        await kit.DownloadAsync(Pilot + "/media/logo.png", CancellationToken.None);

        asked.Should().HaveCount(2).And.OnlyContain(address => address.Host == "pilot.example.test");
    }

    [Fact]
    public async Task Catalogue_ShouldMakeNoCall_WhenEveryAddressIsBlank()
    {
        var asked = new List<Uri>();
        var feed = new CatalogueFeed(
            new HttpClient(new AddressRecorder(asked)),
            Options.Create(new BlogOptions { PlatformBaseUrl = " ", CatalogueBaseUrl = "" }),
            NullLogger<CatalogueFeed>.Instance);

        var snapshot = await feed.GetCatalogueAsync(CancellationToken.None);

        snapshot.Status.Should().Be(CatalogueReleaseStatus.NotReleased);
        asked.Should().BeEmpty();
    }

    /// <summary>Notes each address asked for and answers an empty feed.</summary>
    private sealed class AddressRecorder(List<Uri> asked) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            asked.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent("[]") });
        }
    }
}
