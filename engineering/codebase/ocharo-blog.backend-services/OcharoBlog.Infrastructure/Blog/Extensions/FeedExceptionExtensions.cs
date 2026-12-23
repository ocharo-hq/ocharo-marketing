using System.Text.Json;

namespace OcharoBlog.Infrastructure.Blog.Extensions;

/// <summary>Extends an exception with whether the feed being read caused it.</summary>
internal static class FeedExceptionExtensions
{
    /// <summary>Tells whether a feed was unreachable, timed out or answered something unreadable.</summary>
    /// <param name="exception">The exception the read ended with.</param>
    /// <param name="ct">The caller's cancellation token.</param>
    /// <returns><c>false</c> when the caller cancelled the read, or for a defect of ours.</returns>
    public static bool IsFeedFailure(this Exception exception, CancellationToken ct)
    {
        // A timeout cancels the read as well; only the caller's own token tells the two apart.
        if (exception is OperationCanceledException) return !ct.IsCancellationRequested;

        return exception is HttpRequestException
            or IOException
            or JsonException
            or KeyNotFoundException
            or InvalidOperationException
            or FormatException;
    }
}
