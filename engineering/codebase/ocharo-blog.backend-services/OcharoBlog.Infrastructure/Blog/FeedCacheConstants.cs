namespace OcharoBlog.Infrastructure.Blog;

/// <summary>Holds how long a public feed's answer serves the pages that may lag behind it.</summary>
internal static class FeedCacheConstants
{
    /// <summary>Holds the time a read answer stays in use, the <c>max-age</c> Brand declares.</summary>
    public static readonly TimeSpan AnswerLifetime = TimeSpan.FromMinutes(1);

    /// <summary>Holds the time a failed read stays in use before the feed is asked again.</summary>
    public static readonly TimeSpan FailureLifetime = TimeSpan.FromSeconds(10);
}
