using System.Net.Mime;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog.Models;

namespace OcharoBlog.Infrastructure.Blog.Integrations.Marketing;

/// <summary>Connects to Ocharo Marketing's public API for visitors' enquiries.</summary>
public sealed class MarketingInquiryClient(HttpClient http, IOptions<BlogOptions> options)
{
    private const string InquiriesPath = "/api/public/inquiries";
    private const int MaximumBodyBytes = 65_536;

    /// <summary>Gets whether <c>Blog:MarketingBaseUrl</c> names a plain HTTPS address.</summary>
    public bool IsConfigured =>
        Uri.TryCreate(options.Value.MarketingBaseUrl, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0;

    /// <summary>Posts an enquiry and reads the answer, refusals included.</summary>
    /// <param name="enquiry">The body to send, unchanged.</param>
    /// <param name="ct">The caller's cancellation.</param>
    /// <exception cref="HttpRequestException">Marketing could not be reached.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled, or the client's timeout passed.</exception>
    public async Task<InquiryReply> SubmitAsync(JsonElement enquiry, CancellationToken ct)
    {
        // The client's own timeout stops at the headers; the body is read under the same limit.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (http.Timeout != Timeout.InfiniteTimeSpan) deadline.CancelAfter(http.Timeout);
        var address = options.Value.MarketingBaseUrl!.TrimEnd('/') + InquiriesPath;
        // The text as it came: written again, each Cyrillic letter would take six bytes of Marketing's limit, not two.
        using var body = new StringContent(enquiry.GetRawText(), Encoding.UTF8, MediaTypeNames.Application.Json);
        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = body };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        var answer = await ReadBodyAsync(response.Content, deadline.Token);

        return new InquiryReply
        {
            StatusCode = (int)response.StatusCode,
            MediaType = response.Content.Headers.ContentType?.MediaType,
            Body = answer,
            Reference = response.IsSuccessStatusCode ? ReadReference(answer) : null,
            RetryAfter =
                response.Headers.TryGetValues("Retry-After", out var retries) ? retries.FirstOrDefault() : null,
            Challenges = response.Headers.TryGetValues("WWW-Authenticate", out var challenges) ? [.. challenges] : [],
            AllowedMethods = response.Headers.TryGetValues("Allow", out var allowed)
                || response.Content.Headers.TryGetValues("Allow", out allowed)
                    ? [.. allowed]
                    : [],
        };
    }

    /// <summary>Reads the reference Marketing gives an enquiry it saved; none in any other answer.</summary>
    private static string? ReadReference(string? answer)
    {
        try
        {
            using var document = JsonDocument.Parse(answer ?? "");
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("reference", out var reference)
                && reference.ValueKind == JsonValueKind.String
                && reference.GetString() is { } text
                && !string.IsNullOrWhiteSpace(text)
                    ? text
                    : null;
        }
        // A half of a surrogate pair is JSON, but no text.
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Reads the answer's body; none when it is longer than <see cref="MaximumBodyBytes"/>.</summary>
    private static async Task<string?> ReadBodyAsync(HttpContent content, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + count > MaximumBodyBytes) return null;
            buffer.Write(chunk, 0, count);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
