import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { TashkentExtensions } from '../src/TashkentExtensions';

// A browser far from Tashkent must read and show the same wall time.
beforeEach(() => vi.stubEnv('TZ', 'Europe/London'));
afterEach(() => vi.unstubAllEnvs());

describe('Tashkent wall time', () => {
  it('runs in another zone than Tashkent', () => {
    expect(new Date('2026-10-01T12:30').toISOString()).toBe('2026-10-01T11:30:00.000Z');
  });

  it('converts a wall time to its instant and refuses one that names no real minute', () => {
    expect(TashkentExtensions.toInstant('2026-10-01T12:30')).toBe('2026-10-01T07:30:00.000Z');
    expect(TashkentExtensions.toInstant('2026-02-30T12:30')).toBeNull();
    expect(TashkentExtensions.toInstant('2026-10-01T25:30')).toBeNull();
    expect(TashkentExtensions.toInstant('Tomorrow')).toBeNull();
    expect(TashkentExtensions.toInstant('')).toBeNull();
  });

  it('shows an instant as the wall time its input takes, across midnight too', () => {
    expect(TashkentExtensions.toWallTime('2026-10-01T07:30:00Z')).toBe('2026-10-01T12:30');
    expect(TashkentExtensions.toWallTime('2026-12-31T20:15:00Z')).toBe('2027-01-01T01:15');
    expect(TashkentExtensions.toWallTime(null)).toBe('');
    expect(TashkentExtensions.toWallTime('not a date')).toBe('');
  });
});
