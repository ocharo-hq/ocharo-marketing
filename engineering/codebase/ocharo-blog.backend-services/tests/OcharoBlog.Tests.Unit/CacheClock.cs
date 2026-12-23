using Microsoft.Extensions.Internal;

namespace OcharoBlog.Tests.Unit;

/// <summary>Represents the clock a memory cache expires its entries by, moved by the test.</summary>
internal sealed class CacheClock : ISystemClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow { get; private set; } = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Moves the clock forward.</summary>
    /// <param name="time">The time that passes.</param>
    public void Advance(TimeSpan time)
    {
        UtcNow += time;
    }
}
