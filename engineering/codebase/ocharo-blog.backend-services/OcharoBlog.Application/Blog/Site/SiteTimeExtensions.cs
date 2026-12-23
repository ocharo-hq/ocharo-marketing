namespace OcharoBlog.Application.Blog.Site;

/// <summary>Extends an instant with the local time public pages print.</summary>
internal static class SiteTimeExtensions
{
    /// <summary>Holds the IANA identifier of the zone the site is edited in.</summary>
    private const string ZoneId = "Asia/Tashkent";

    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(ZoneId);

    /// <summary>Converts an instant to the site's local time.</summary>
    /// <param name="instant">The instant to print.</param>
    /// <returns>The same instant with the site's offset.</returns>
    public static DateTimeOffset ToSiteTime(this DateTimeOffset instant)
    {
        return TimeZoneInfo.ConvertTime(instant, Zone);
    }
}
