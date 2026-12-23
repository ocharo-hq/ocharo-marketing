using System.Net;
using System.Text;
using AwesomeAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Application.Inquiries.Enums;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Inquiries.Services;
using OcharoMarketing.Tests.Support.Automation;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Inquiries;

/// <summary>The three answers about a piece, and how long one catalogue read gives them.</summary>
public sealed class PublishedProductVerifierTests : IDisposable
{
    private readonly CatalogueStub _catalogue = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UnixEpoch);
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    public void Dispose()
    {
        _cache.Dispose();
        _catalogue.Dispose();
    }

    [Theory]
    [InlineData("uz")]
    [InlineData("ru")]
    [InlineData("en")]
    public async Task Verify_ShouldAnswerPublished_WhenAnyLanguageListsThePiece(string locale)
    {
        _catalogue.Add("another");
        _catalogue.ProductsIn[locale] = [_catalogue.Entry("nimcha-v01")];

        (await Verifier().VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.Published);
    }

    [Fact]
    public async Task Verify_ShouldAnswerNotPublished_WhenAWholeReadLacksThePiece()
    {
        _catalogue.Add("another");

        (await Verifier().VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.NotPublished);
    }

    [Fact]
    public async Task Verify_ShouldAnswerPublished_WhenTheListedPieceIsOtherwiseMalformed()
    {
        _catalogue.Add("nimcha-v01").AsObject().Remove("images");

        (await Verifier().VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.Published);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, """{"products":[]}""")]
    [InlineData(HttpStatusCode.OK, """{"products":[{"name":"no id"},{"id":"another"}]}""")]
    [InlineData(HttpStatusCode.OK, """{"products":[{"id":"\ud800"},{"id":"another"}]}""")]
    public async Task Verify_ShouldAnswerUnknown_WhenTheFeedCannotBeReadWhole(HttpStatusCode status, string body)
    {
        Answer(status, body);

        (await Verifier().VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.Unknown);
    }

    [Fact]
    public async Task Verify_ShouldAnswerUnknown_WhenOneLanguageFails()
    {
        _catalogue.Add("another");
        _catalogue.Override = path => Task.FromResult(path.EndsWith("ru")
            ? new HttpResponseMessage(HttpStatusCode.BadGateway)
            : null);

        var verifier = Verifier();

        (await verifier.VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.Unknown);
        (await verifier.VerifyAsync("another", default)).Should().Be(ProductPublicationStatus.Published);
    }

    [Fact]
    public async Task Verify_ShouldAnswerUnknown_WhenTheCatalogueHangs()
    {
        _catalogue.Override = async _ =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan);
            return null;
        };

        var answer = await Verifier(TimeSpan.FromMilliseconds(100)).VerifyAsync("nimcha-v01", default);

        answer.Should().Be(ProductPublicationStatus.Unknown);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Verify_ShouldAnswerUnknown_WhenNoCatalogueIsConfigured(string? address)
    {
        var verifier = Verifier(address: address);

        (await verifier.VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.Unknown);
        _catalogue.FeedReads.Should().Be(0);
    }

    [Fact]
    public async Task Verify_ShouldReadOnce_WhenManyAskAtOnce()
    {
        _catalogue.Add("nimcha-v01");
        var opened = new TaskCompletionSource();
        _catalogue.Override = async _ =>
        {
            await opened.Task;
            return null;
        };

        var asked = Enumerable.Range(0, 8).Select(_ => Verifier().VerifyAsync("nimcha-v01", default)).ToArray();
        opened.SetResult();

        (await Task.WhenAll(asked)).Should().AllBeEquivalentTo(ProductPublicationStatus.Published);
        _catalogue.FeedReads.Should().Be(3);
    }

    [Fact]
    public async Task Verify_ShouldConfirmFromOneRead_UntilAMinutePasses()
    {
        _catalogue.Add("nimcha-v01");
        await Verifier().VerifyAsync("nimcha-v01", default);
        Answer(HttpStatusCode.ServiceUnavailable, "");

        _clock.Advance(TimeSpan.FromSeconds(59));
        (await Verifier().VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.Published);

        _clock.Advance(TimeSpan.FromSeconds(1));
        (await Verifier().VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.Unknown);
    }

    [Fact]
    public async Task Verify_ShouldReadAgainBeforeRefusing_WhenThePieceCameOutAfterTheLastRead()
    {
        _catalogue.Add("another");
        await Verifier().VerifyAsync("another", default);
        _catalogue.Add("nimcha-v01");

        _clock.Advance(TimeSpan.FromSeconds(10));

        (await Verifier().VerifyAsync("nimcha-v01", default)).Should().Be(ProductPublicationStatus.Published);
    }

    [Fact]
    public async Task Verify_ShouldFinishTheReadForTheOthers_WhenTheFirstVisitorLeaves()
    {
        _catalogue.Add("nimcha-v01");
        var opened = new TaskCompletionSource();
        _catalogue.Override = async _ =>
        {
            await opened.Task;
            return null;
        };
        using var visit = new CancellationTokenSource();

        var first = Verifier().VerifyAsync("nimcha-v01", visit.Token);
        var second = Verifier().VerifyAsync("nimcha-v01", default);
        await visit.CancelAsync();
        opened.SetResult();

        (await second).Should().Be(ProductPublicationStatus.Published);
        (await first).Should().Be(ProductPublicationStatus.Published);
        _catalogue.FeedReads.Should().Be(3);
    }

    private void Answer(HttpStatusCode status, string body) => _catalogue.Override = _ =>
        Task.FromResult<HttpResponseMessage?>(new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });

    /// <summary>A verifier as the host builds one per call: a client of its own over the shared cache.</summary>
    private PublishedProductVerifier Verifier(TimeSpan? timeout = null, string? address = CatalogueStub.Origin) => new(
        new HttpClient(_catalogue, disposeHandler: false) { Timeout = timeout ?? TimeSpan.FromSeconds(5) },
        new MarketingOptions { CatalogueBaseUrl = address },
        _clock,
        NullLogger<PublishedProductVerifier>.Instance,
        _cache);
}
