using System.Net;
using System.Net.Http.Json;

namespace OcharoBlog.Tests.Unit;

/// <summary>Represents a public feed's host: it gives the answer the test set and counts the calls.</summary>
internal sealed class FeedHandler : HttpMessageHandler
{
    /// <summary>Gets or sets how the feed answers a call.</summary>
    public required Func<HttpResponseMessage> Answer { get; set; }

    /// <summary>Gets the calls that reached the feed.</summary>
    public int Calls { get; private set; }

    /// <summary>Creates an answer that carries a payload as JSON.</summary>
    /// <param name="payload">The payload to write.</param>
    /// <returns>The answer, made anew for each call.</returns>
    public static Func<HttpResponseMessage> Json(object payload)
    {
        return () => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(payload) };
    }

    /// <summary>Creates an answer with a status and no JSON.</summary>
    /// <param name="status">The status to answer with.</param>
    /// <returns>The answer, made anew for each call.</returns>
    public static Func<HttpResponseMessage> Status(HttpStatusCode status)
    {
        return () => new HttpResponseMessage(status) { Content = new StringContent("<p>Not a feed</p>") };
    }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Calls++;
        return Task.FromResult(Answer());
    }
}
