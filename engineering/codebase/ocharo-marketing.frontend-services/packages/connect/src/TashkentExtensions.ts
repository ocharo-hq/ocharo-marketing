/** Extends Tashkent wall times (`2026-10-01T12:30`, a date-time input's value) with their instants. */
export const TashkentExtensions = {
  /** @internal A date-time input's value, to the minute. */
  WallTimeRegex: /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/,
  /** @internal Tashkent's offset, the same all year. */
  Offset: '+05:00',
  /** @internal The same offset (ms). */
  OffsetMs: 5 * 60 * 60 * 1000,

  /** Converts a wall time to its UTC instant, or `null` when it names no real minute. */
  toInstant(wallTime: string): string | null {
    if (!TashkentExtensions.WallTimeRegex.test(wallTime)) return null;
    const instant = new Date(`${wallTime}:00${TashkentExtensions.Offset}`);
    if (!Number.isFinite(instant.getTime())) return null;
    return TashkentExtensions.toWallTime(instant) === wallTime ? instant.toISOString() : null;
  },

  /** Converts an instant to its wall time, or `''` when there is none to show. */
  toWallTime(instant: string | Date | null | undefined): string {
    if (!instant) return '';
    const time = new Date(instant).getTime();
    return Number.isFinite(time) ? new Date(time + TashkentExtensions.OffsetMs).toISOString().slice(0, 16) : '';
  },
} as const;
