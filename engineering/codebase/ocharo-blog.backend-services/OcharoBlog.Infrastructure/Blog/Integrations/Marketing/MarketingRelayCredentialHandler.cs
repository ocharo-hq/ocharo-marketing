using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Http.Auth.OAuth2ClientCredentials;

namespace OcharoBlog.Infrastructure.Blog.Integrations.Marketing;

/// <summary>Names Blog to Marketing on each enquiry, by a service token of Blog's own Identity client.</summary>
/// <remarks>Without a token the enquiry goes unnamed, under Marketing's limit per address.</remarks>
public sealed partial class MarketingRelayCredentialHandler(
    IHttpClientFactory clients,
    IOptionsMonitor<OAuth2ClientCredentialsOptions> credentials,
    ILogger<MarketingRelayCredentialHandler> logger) : DelegatingHandler
{
    /// <summary>Names the client that only obtains the token.</summary>
    public const string ClientName = "ocharo-inquiries-credential";

    /// <summary>The scope Marketing asks of a relay.</summary>
    public const string Scope = "marketing.inquiries.relay";

    /// <summary>How long an enquiry waits for its token.</summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(3);

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = await FindCredentialAsync(ct);
        return await base.SendAsync(request, ct);
    }

    /// <summary>Obtains the token; none when the client is not set up or Identity grants none.</summary>
    private async Task<AuthenticationHeaderValue?> FindCredentialAsync(CancellationToken ct)
    {
        var client = credentials.Get(ClientName);
        if (client.TokenEndpoint is not { } endpoint || string.IsNullOrWhiteSpace(client.ClientSecret)) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            using var response = await clients.CreateClient(ClientName).SendAsync(request, ct);
            return request.Headers.Authorization;
        }
        catch (Exception e) when (!ct.IsCancellationRequested
            && e is HttpRequestException or AppException or JsonException or InvalidOperationException
                or OperationCanceledException)
        {
            LogUnnamed(e);
            return null;
        }
    }

    [LoggerMessage(EventId = 2503, Level = LogLevel.Warning,
        Message = "Identity gave no token for Marketing; an enquiry goes on without Blog's name.")]
    private partial void LogUnnamed(Exception exception);

    /// <summary>Ends the token client's request once the token is on it, so nothing leaves the host.</summary>
    /// <remarks>The SDK reads a client-credentials token only on the way of a request.</remarks>
    public sealed class Terminus : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NoContent) { RequestMessage = request });
    }
}
