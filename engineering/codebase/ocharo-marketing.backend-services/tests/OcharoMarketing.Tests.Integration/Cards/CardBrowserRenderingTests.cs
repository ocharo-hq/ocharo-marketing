using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Infrastructure.Cards.Brokers;
using OcharoMarketing.Infrastructure.Cards.Services;
using OcharoMarketing.Infrastructure.Cards.Settings;
using OcharoMarketing.Tests.Support;
using SkiaSharp;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Cards;

/// <summary>Verifies the browser's card exports; needs Playwright's Chromium.</summary>
public sealed class CardBrowserRenderingTests : IAsyncLifetime
{
    private readonly PlaywrightDocumentRenderingBroker broker = new(
        new CardRendererSettings(),
        TimeProvider.System,
        NullLogger<PlaywrightDocumentRenderingBroker>.Instance);

    private readonly HtmlCardRenderingService service;

    public CardBrowserRenderingTests() => service = new HtmlCardRenderingService(broker);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await broker.DisposeAsync();

    [Fact]
    [Trait("Category", "Browser")]
    public async Task RenderPng_ShouldExportExactCardDimensionsAndAnAtlasPdf()
    {
        CardPreview preview = service.Compose(CardFixtures.Input("Nimcha"));
        byte[] png = await service.RenderPngAsync(preview.Html, CancellationToken.None);
        using SKBitmap rendered = SKBitmap.Decode(png);
        rendered.Width.Should().Be(1080);
        rendered.Height.Should().Be(1350);
        byte[] pdf = await service.RenderAtlasPdfAsync(
            new[] { new CardAtlasItem("Nimcha", "T02 · bone", png, "Exact selected card output") },
            CancellationToken.None);
        System.Text.Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
    }

    [Fact]
    [Trait("Category", "Browser")]
    public async Task RenderPng_ShouldRejectTheCardInsteadOfShrinkingText_WhenCopyWouldClip()
    {
        CardPreview preview = service.Compose(
            CardFixtures.Input(string.Join(" ", Enumerable.Repeat("Long garment", 10))));
        await FluentActions.Awaiting(() =>
            service
                .RenderPngAsync(preview.Html, CancellationToken.None))
                .Should()
                .ThrowExactlyAsync<CardRenderingException>();
    }

    [Fact]
    [Trait("Category", "Browser")]
    public async Task RenderPng_ShouldShareOneBrowser_WhenCardsRenderTogether()
    {
        var html = service.Compose(CardFixtures.Input("Nimcha")).Html;

        var renders = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => service.RenderPngAsync(html, CancellationToken.None)));

        renders.Should().OnlyContain(png => png.SequenceEqual(renders[0]));
        broker.Browser!.Contexts.Should().BeEmpty();
        var first = broker.Browser;
        await service.RenderPngAsync(html, CancellationToken.None);
        broker.Browser.Should().BeSameAs(first);
    }

    [Fact]
    [Trait("Category", "Browser")]
    public async Task RenderPng_ShouldStartANewBrowser_WhenTheSharedOneDied()
    {
        var html = service.Compose(CardFixtures.Input("Nimcha")).Html;
        await service.RenderPngAsync(html, CancellationToken.None);
        var dead = broker.Browser!;
        await dead.CloseAsync();

        var png = await service.RenderPngAsync(html, CancellationToken.None);

        png.Should().NotBeEmpty();
        broker.Browser.Should().NotBeSameAs(dead);
    }

    [Fact]
    [Trait("Category", "Browser")]
    public async Task RenderPng_ShouldStopPromptly_WheneverItIsCancelled()
    {
        var html = service.Compose(CardFixtures.Input("Nimcha")).Html;
        await service.RenderPngAsync(html, CancellationToken.None);

        // Each delay stops the render at another step: a page closed while it opens once never answered.
        for (var delay = 0; delay <= 60; delay += 4)
        {
            using var stop = new CancellationTokenSource();
            var render = service.RenderPngAsync(html, stop.Token);
            await Task.Delay(delay);
            await stop.CancelAsync();
            await FluentActions.Awaiting(() => render.WaitAsync(TimeSpan.FromSeconds(10)))
                .Should().ThrowAsync<OperationCanceledException>($"it was stopped after {delay}ms");
        }

        (await service.RenderPngAsync(html, CancellationToken.None)).Should().NotBeEmpty();
        broker.Browser!.Contexts.Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Browser")]
    public async Task Dispose_ShouldCloseTheBrowserAndRefuseLaterRenders()
    {
        (await broker.FindUnavailableReasonAsync(CancellationToken.None)).Should().BeNull();
        var browser = broker.Browser!;

        await broker.DisposeAsync();

        browser.IsConnected.Should().BeFalse();
        await FluentActions
            .Awaiting(() => broker.RenderPngAsync("<html></html>", CancellationToken.None))
            .Should().ThrowExactlyAsync<ObjectDisposedException>();
    }
}
