using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace OcharoMarketing.Tests.Support.Providers;

/// <summary>Reads each provider call whole, keeps its path and answers it by a test's script.</summary>
public sealed class ScriptedProviderHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    /// <summary>Gets the path of each call, in order.</summary>
    public ConcurrentQueue<string> Paths { get; } = new();

    /// <summary>A whole JSON answer.</summary>
    public static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>An answer whose headers and first bytes arrive and whose body never ends.</summary>
    public static HttpResponseMessage Stalled(HttpStatusCode status, byte[]? first = null) =>
        new(status) { Content = new StreamContent(new StalledStream(first)) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.Content is not null) await request.Content.CopyToAsync(Stream.Null, ct);
        Paths.Enqueue(request.RequestUri!.AbsolutePath);
        return answer(request);
    }
}
