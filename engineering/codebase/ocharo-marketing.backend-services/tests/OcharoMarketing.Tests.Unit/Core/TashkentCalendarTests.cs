using AwesomeAssertions;
using OcharoMarketing.Domain.Core;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Core;

/// <summary>Days and weeks as the brand's time zone, five hours ahead of UTC, reads them.</summary>
public sealed class TashkentCalendarTests
{
    [Theory]
    [InlineData("2026-09-28T18:59:59Z", "2026-09-28", 1)]
    [InlineData("2026-09-28T19:00:00Z", "2026-09-29", 2)]
    [InlineData("2026-10-04T12:00:00Z", "2026-10-04", 7)]
    public void DateOf_ShouldTurnAtLocalMidnight(string instant, string date, int weekday)
    {
        var local = TashkentCalendar.DateOf(DateTimeOffset.Parse(instant));

        local.Should().Be(DateOnly.Parse(date));
        TashkentCalendar.WeekdayOf(local).Should().Be(weekday);
    }

    [Theory]
    [InlineData("2026-09-27T18:59:59Z", "2026-09-20T19:00:00Z")]
    [InlineData("2026-09-27T19:00:00Z", "2026-09-27T19:00:00Z")]
    [InlineData("2026-10-04T18:59:59Z", "2026-09-27T19:00:00Z")]
    public void WeekStartOf_ShouldAnswerLocalMondayMidnight(string instant, string start) =>
        TashkentCalendar.WeekStartOf(DateTimeOffset.Parse(instant)).Should().Be(DateTimeOffset.Parse(start));

    [Fact]
    public void InstantOf_ShouldAnswerUtc()
    {
        var instant = TashkentCalendar.InstantOf(new DateOnly(2026, 9, 28), new TimeOnly(19, 0));

        instant.Should().Be(new DateTimeOffset(2026, 9, 28, 14, 0, 0, TimeSpan.Zero));
        instant.Offset.Should().Be(TimeSpan.Zero);
    }
}
