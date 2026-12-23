namespace OcharoMarketing.Domain.Core;

/// <summary>Reads instants as days and weeks in the brand's time zone, and local times as instants.</summary>
public static class TashkentCalendar
{
    /// <summary>The IANA name of the brand's time zone.</summary>
    public const string ZoneId = "Asia/Tashkent";

    /// <summary>Gets the zone; a fixed UTC+5 on a host without time zone data.</summary>
    public static TimeZoneInfo Zone { get; } = Find();

    /// <summary>Returns the local date an instant falls on.</summary>
    /// <param name="instant">The instant.</param>
    public static DateOnly DateOf(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    /// <summary>Returns a date's ISO weekday, 1 for Monday to 7 for Sunday.</summary>
    /// <param name="date">The date.</param>
    public static int WeekdayOf(DateOnly date) => date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;

    /// <summary>Returns the UTC instant of a local date and time of day.</summary>
    /// <param name="date">The local date.</param>
    /// <param name="time">The local time of day.</param>
    public static DateTimeOffset InstantOf(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Returns the UTC instant the local week holding an instant began, Monday 00:00.</summary>
    /// <param name="instant">The instant.</param>
    public static DateTimeOffset WeekStartOf(DateTimeOffset instant)
    {
        var date = DateOf(instant);
        return InstantOf(date.AddDays(1 - WeekdayOf(date)), TimeOnly.MinValue);
    }

    private static TimeZoneInfo Find() =>
        TimeZoneInfo.TryFindSystemTimeZoneById(ZoneId, out var zone)
            ? zone
            : TimeZoneInfo.CreateCustomTimeZone(ZoneId, TimeSpan.FromHours(5), "Tashkent", "Tashkent");
}
