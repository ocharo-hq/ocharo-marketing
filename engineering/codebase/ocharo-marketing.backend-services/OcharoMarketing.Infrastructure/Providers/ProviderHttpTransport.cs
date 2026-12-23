using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Providers;

namespace OcharoMarketing.Infrastructure.Providers;

/// <summary>Sends one bounded provider request without automatic side-effect retries.</summary>
internal static class ProviderHttpTransport
{
    /// <summary>The code of a call its caller stopped before it began: the provider saw nothing of it.</summary>
    internal const string StoppedCode = "cancelled_before_send";

    private const int MaximumResponseBytes = 67_108_864;

    internal static HttpRequestMessage Create(HttpMethod method, string uri, string? token = null)
    {
        var request = new HttpRequestMessage(method, uri);
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    /// <summary>Sends a request once and reads its answer, both within the client's timeout.</summary>
    /// <param name="client">The provider's client.</param>
    /// <param name="request">The request.</param>
    /// <param name="sideEffect">Whether the provider may act on it, so a lost answer leaves it unknown.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    internal static async Task<ProviderHttpReply> SendAsync(
        HttpClient client, HttpRequestMessage request, bool sideEffect, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return new(BrokerOutcome.Unavailable, null, StoppedCode, "The service stopped before the request.");

        // The client's own timeout ends with the headers; a body that stalls must end the call too.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(client.Timeout);

        var body = request.Content is null ? null : new ProviderRequestContent(request.Content);
        request.Content = body;
        var answered = false;
        try
        {
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                deadline.Token);
            answered = true;
            string? requestId = response.Headers.TryGetValues("x-request-id", out var values)
                ? values.FirstOrDefault() : null;
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return new(BrokerOutcome.Unavailable, null, "http_429",
                    "The provider asked to wait before another request.", requestId,
                    await ProviderRetryAfter.ReadAsync(response, deadline.Token));
            if (!response.IsSuccessStatusCode)
            {
                if (!sideEffect && ((int)response.StatusCode >= 500
                    || response.StatusCode == HttpStatusCode.RequestTimeout))
                    return new(BrokerOutcome.Unavailable, null, "http_" + (int)response.StatusCode,
                        "The provider did not answer; its state is unread.", requestId);
                var ambiguous = sideEffect && ((int)response.StatusCode >= 500 ||
                    response.StatusCode == HttpStatusCode.RequestTimeout
                        || (int)response.StatusCode is >= 300 and < 400);
                return new(ambiguous ? BrokerOutcome.Ambiguous : BrokerOutcome.Rejected, null,
                    "http_" + (int)response.StatusCode,
                    ambiguous ? "Provider may have accepted the operation; reconcile before retrying."
                        : "Provider rejected the request; verify access, limits, and content.",
                    requestId);
            }

            if (response.Content.Headers.ContentLength > MaximumResponseBytes)
                return InvalidSuccess(sideEffect, requestId);

            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            using var bounded = new MemoryStream();
            var buffer = new byte[81920];
            while (true)
            {
                var count = await stream.ReadAsync(buffer, deadline.Token);
                if (count == 0) break;
                if (bounded.Length + count > MaximumResponseBytes)
                    return InvalidSuccess(sideEffect, requestId);
                await bounded.WriteAsync(buffer.AsMemory(0, count), deadline.Token);
            }

            using var document = JsonDocument.Parse(bounded.ToArray());
            return new(BrokerOutcome.Succeeded, document.RootElement.Clone(), "accepted",
                "Provider response received.", requestId);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            if (!sideEffect)
                return new(BrokerOutcome.Unavailable, null, "read_failed", "Provider state could not be read.");
            // No byte of the body left this host, so the provider has nothing to act on.
            return body is { IsStarted: false } && !answered
                ? new(BrokerOutcome.Unavailable, null, "not_sent",
                    "The provider could not be reached; nothing was sent.")
                : new(BrokerOutcome.Ambiguous, null, "outcome_unknown",
                    "Provider outcome is unknown; reconcile before retrying.");
        }
    }

    /// <summary>Reads a text, without the characters that cannot be stored; none when it is no text.</summary>
    internal static string? Text(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object &&
           element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? StorableText.Clean(Read(value)) : null;

    private static string Read(JsonElement value)
    {
        try { return value.GetString()!; }
        // The parser reads no half of a surrogate pair; the rest of a paid text must not be lost with it.
        catch (InvalidOperationException) { return JsonText.Unescape(JsonMarshal.GetRawUtf8Value(value)[1..^1]); }
    }

    /// <summary>Reads an id as it stands; none for one that cannot be read or kept.</summary>
    internal static string? Id(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(property, out var value))
            return null;
        try
        {
            var text = value.ValueKind == JsonValueKind.String ? value.GetString()
                : value.ValueKind == JsonValueKind.Number ? value.GetRawText() : null;
            return !string.IsNullOrWhiteSpace(text) && text.Length <= 200 && !text.Any(char.IsControl) ? text : null;
        }
        catch (InvalidOperationException)
        {
            // It holds half of a surrogate pair.
            return null;
        }
    }

    private static ProviderHttpReply InvalidSuccess(bool sideEffect, string? requestId)
        => new(sideEffect ? BrokerOutcome.Ambiguous : BrokerOutcome.Rejected, null, "invalid_response",
            "Provider response could not establish a usable result.", requestId);
}
