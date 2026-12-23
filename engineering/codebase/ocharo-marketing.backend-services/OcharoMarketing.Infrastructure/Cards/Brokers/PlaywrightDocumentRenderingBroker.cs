using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Cards.Brokers;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Infrastructure.Cards.Settings;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Cards.Brokers;

/// <summary>Integrates Playwright Chromium for offline HTML artwork and PDF rendering, in one shared browser.</summary>
/// <remarks>Missing fonts, images, or overflowing essential copy fail the export.</remarks>
public sealed partial class PlaywrightDocumentRenderingBroker(
    CardRendererSettings settings,
    TimeProvider time,
    ILogger<PlaywrightDocumentRenderingBroker> logger) : IDocumentRenderingBroker, IAsyncDisposable
{
    /// <summary>What every render answers on a host whose browser does not start.</summary>
    internal const string UnavailableMessage =
        "This server has no working browser, so cards and the PDF atlas cannot be rendered.";

    /// <summary>How long a failed start answers for the next ones.</summary>
    internal static readonly TimeSpan UnavailableFor = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(10);

    private readonly TimeSpan renderTimeout = TimeSpan.FromMilliseconds(settings.TimeoutMilliseconds * 2);
    private readonly SemaphoreSlim renders = new(settings.MaximumConcurrentRenders);
    private readonly SemaphoreSlim opening = new(1, 1);
    private IPlaywright? driver;
    private DateTimeOffset unavailableUntil = DateTimeOffset.MinValue;
    private bool isDisposed;

    /// <summary>Gets the running browser; null before the first render and after disposal.</summary>
    internal IBrowser? Browser { get; private set; }

    /// <inheritdoc />
    public Task<byte[]> RenderPngAsync(string html, CancellationToken cancellationToken) =>
        RenderAsync(html, false, cancellationToken);

    /// <inheritdoc />
    public Task<byte[]> RenderPdfAsync(string html, CancellationToken cancellationToken) =>
        RenderAsync(html, true, cancellationToken);

    /// <inheritdoc />
    public async Task<string?> FindUnavailableReasonAsync(CancellationToken cancellationToken)
    {
        try
        {
            await OpenBrowserAsync(cancellationToken);
            return null;
        }
        catch (AppException unavailable)
        {
            return unavailable.Error.Message;
        }
    }

    /// <summary>Closes the browser and its driver.</summary>
    public async ValueTask DisposeAsync()
    {
        await opening.WaitAsync();
        try
        {
            isDisposed = true;
            await CloseBrowserAsync();
        }
        finally
        {
            opening.Release();
        }
    }

    private async Task<byte[]> RenderAsync(string html, bool pdf, CancellationToken cancellationToken)
    {
        await renders.WaitAsync(cancellationToken);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                var browser = await OpenBrowserAsync(cancellationToken);
                IBrowserContext? context = null;
                try
                {
                    context = await OpenContextAsync(browser).WaitAsync(renderTimeout);
                    // A step on a page that closes under it may never end, so the wait ends instead of the step.
                    return await DrawAsync(context, html, pdf).WaitAsync(renderTimeout, cancellationToken);
                }
                // A browser that opens no page is dead even while it still reads as connected.
                catch (Exception exception)
                    when (IsBrowserFailure(exception) && attempt == 1 && (context is null || !browser.IsConnected))
                {
                    LogBrowserLost(exception);
                    await DiscardAsync(browser);
                }
                finally
                {
                    if (context is not null)
                        await CloseQuietlyAsync(context.CloseAsync());
                }
            }
        }
        finally
        {
            renders.Release();
        }
    }

    private static Task<IBrowserContext> OpenContextAsync(IBrowser browser) =>
        browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1080, Height = 1350 },
            DeviceScaleFactor = 1,
            JavaScriptEnabled = false,
            ServiceWorkers = ServiceWorkerPolicy.Block,
            Offline = true,
        });

    private async Task<byte[]> DrawAsync(IBrowserContext context, string html, bool pdf)
    {
        await context.RouteAsync("**/*", route => route.AbortAsync());
        IPage page = await context.NewPageAsync();
        page.SetDefaultTimeout(settings.TimeoutMilliseconds);
        await page.SetContentAsync(html, new PageSetContentOptions { WaitUntil = WaitUntilState.Load });
        await page.EvaluateAsync(
            "async () => { await document.fonts.ready; await Promise.all([...document.images].map(i => "
                + "i.decode())); }");
        bool fontsReady = await page.EvaluateAsync<bool>(
            "() => document.fonts.check('600 72px CardSerif') && document.fonts.check('400 42px CardSans')");
        if (!fontsReady) throw new CardRenderingException("A bundled card font could not be loaded.");
        bool overflowing = await page.EvaluateAsync<bool>(
            "() => [...document.querySelectorAll('[data-fit]')].some(e => e.scrollHeight > e.clientHeight + 1 "
                + "|| e.scrollWidth > e.clientWidth + 1)");
        if (overflowing)
            throw new CardRenderingException("Card text exceeds its layout. Shorten the copy before exporting.");
        if (pdf)
        {
            return await page.PdfAsync(new PagePdfOptions
            {
                Format = "A4",
                Landscape = true,
                PrintBackground = true,
                PreferCSSPageSize = true,
            });
        }
        return await page.Locator("#card").ScreenshotAsync(new LocatorScreenshotOptions
        {
            Type = ScreenshotType.Png,
            Animations = ScreenshotAnimations.Disabled,
        });
    }

    /// <summary>Returns the running browser, starting one when there is none or it died.</summary>
    private async Task<IBrowser> OpenBrowserAsync(CancellationToken cancellationToken)
    {
        await opening.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(isDisposed, this);
            if (Browser is { IsConnected: true } running)
                return running;
            if (time.GetUtcNow() < unavailableUntil)
                throw Unavailable();

            await CloseBrowserAsync();
            try
            {
                driver = await Playwright.CreateAsync();
                return Browser = await driver.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
                {
                    Headless = true,
                    ExecutablePath = settings.ExecutablePath,
                    Timeout = settings.TimeoutMilliseconds,
                });
            }
            catch (Exception exception)
            {
                LogBrowserUnavailable(exception);
                unavailableUntil = time.GetUtcNow() + UnavailableFor;
                await CloseBrowserAsync();
                throw Unavailable();
            }
        }
        finally
        {
            opening.Release();
        }
    }

    private async Task DiscardAsync(IBrowser dead)
    {
        await opening.WaitAsync();
        try
        {
            if (ReferenceEquals(Browser, dead))
                await CloseBrowserAsync();
        }
        finally
        {
            opening.Release();
        }
    }

    private async Task CloseBrowserAsync()
    {
        if (Browser is { } browser)
            await CloseQuietlyAsync(browser.CloseAsync());
        driver?.Dispose();
        Browser = null;
        driver = null;
    }

    /// <summary>Waits for a close, which a dead browser may refuse or never answer.</summary>
    private static async Task CloseQuietlyAsync(Task closing)
    {
        try
        {
            await closing.WaitAsync(CloseTimeout);
        }
        catch (Exception exception) when (IsBrowserFailure(exception))
        {
        }
    }

    private static bool IsBrowserFailure(Exception exception) => exception is PlaywrightException or TimeoutException;

    private static AppException Unavailable() => new(MarketingErrors.Unavailable(UnavailableMessage));

    [LoggerMessage(EventId = 5101, Level = LogLevel.Warning,
        Message = "Card browser did not start; renders fail until it does")]
    private partial void LogBrowserUnavailable(Exception exception);

    [LoggerMessage(EventId = 5102, Level = LogLevel.Warning,
        Message = "Card browser was lost; the render runs again in a new one")]
    private partial void LogBrowserLost(Exception exception);
}
