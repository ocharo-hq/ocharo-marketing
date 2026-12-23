namespace OcharoMarketing.Infrastructure.Providers;

/// <summary>Creates the connection handler of every provider client.</summary>
public static class ProviderHttpHandlerFactory
{
    /// <summary>Creates a handler that follows no redirect and writes no trace span.</summary>
    /// <remarks>Never trace these calls: Telegram's address carries the bot token.</remarks>
    public static HttpMessageHandler Create()
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            // Without a propagator the runtime leaves out the handler that opens spans.
            ActivityHeadersPropagator = null,
            ConnectTimeout = TimeSpan.FromSeconds(15),
        };
    }
}
