using System.Globalization;
using System.Text.Json;

namespace OcharoMarketing.Infrastructure.Providers;

/// <summary>Reads how long a provider asks to wait after it refused a call for its rate.</summary>
internal static class ProviderRetryAfter
{
    private const int MaximumBodyBytes = 65_536;

    /// <summary>Returns the wait from the header, Telegram's body or X's reset time; none when absent.</summary>
    /// <param name="response">The refusal.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    internal static async Task<TimeSpan?> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var now = response.Headers.Date ?? DateTimeOffset.UtcNow;
        var wait = response.Headers.RetryAfter?.Delta
            ?? response.Headers.RetryAfter?.Date - now
            ?? await BodyAsync(response, cancellationToken)
            ?? Reset(response) - now;

        return wait > TimeSpan.Zero ? wait : null;
    }

    private static DateTimeOffset? Reset(HttpResponseMessage response) =>
        response.Headers.TryGetValues("x-rate-limit-reset", out var values)
            && long.TryParse(values.FirstOrDefault(), CultureInfo.InvariantCulture, out var seconds)
            && seconds is > 0 and < 253_402_300_800
            ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    private static async Task<TimeSpan?> BodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > MaximumBodyBytes) return null;
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var body = new byte[MaximumBodyBytes];
            var count = await stream.ReadAtLeastAsync(body, body.Length, throwOnEndOfStream: false, cancellationToken);
            using var document = JsonDocument.Parse(body.AsMemory(0, count));
            return ProviderReadEvidence.TryObject(document.RootElement, "parameters", out var parameters)
                && parameters.TryGetProperty("retry_after", out var seconds)
                && seconds.ValueKind == JsonValueKind.Number
                && seconds.TryGetInt32(out var value)
                ? TimeSpan.FromSeconds(value) : null;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            // The refusal stands without the hint: the caller waits its own delay.
            return null;
        }
    }
}
