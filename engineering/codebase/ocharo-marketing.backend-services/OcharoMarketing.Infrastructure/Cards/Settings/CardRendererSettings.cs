namespace OcharoMarketing.Infrastructure.Cards.Settings;

/// <summary>Configures the browser that renders cards.</summary>
/// <param name="ExecutablePath">The browser to start; none for the one Playwright installs.</param>
/// <param name="TimeoutMilliseconds">The longest wait for a start or one page step; a render gets twice.</param>
/// <param name="MaximumConcurrentRenders">The most renders at once; above zero.</param>
public sealed record CardRendererSettings(
    string? ExecutablePath = null,
    int TimeoutMilliseconds = 30000,
    int MaximumConcurrentRenders = 2);
