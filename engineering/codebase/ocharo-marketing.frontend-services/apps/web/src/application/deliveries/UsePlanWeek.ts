import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';
import { computed, ref } from 'vue';

import type { ScheduleModel } from '../../domain/marketing';
import type { PlanRange } from './PlanRangeExtensions';
import { useWeekPlans } from './UseWeekPlans';

/** Represents one Tashkent day of the shown week. */
export interface PlanDay {
  /** The calendar date, `2026-10-01`. */
  readonly date: string;
  readonly plans: readonly ScheduleModel[];
}

/** @internal One day (ms). */
const DayMs = 24 * 60 * 60 * 1000;
/** @internal The days of a week. */
const WeekLength = 7;

/** @internal Moves a calendar date by whole days. */
function shift(date: string, days: number): string {
  return new Date(Date.parse(`${date}T00:00:00Z`) + days * DayMs).toISOString().slice(0, 10);
}

/** @internal Finds the Monday of a date's week. */
function mondayOf(date: string): string {
  return shift(date, -((new Date(`${date}T00:00:00Z`).getUTCDay() + 6) % WeekLength));
}

/** @internal Reads the Tashkent date of an instant, `''` when it names none. */
function dateOf(instant: string | Date): string {
  return TashkentExtensions.toWallTime(instant).slice(0, 10);
}

/** Manages the week the calendar shows, the current one first. */
export function usePlanWeek(now: () => number) {
  const today = computed(() => dateOf(new Date(now())));
  /** How many weeks from the current one. */
  const offset = ref(0);
  const monday = computed(() => shift(mondayOf(today.value), offset.value * WeekLength));
  const range = computed<PlanRange>(() => ({
    from: TashkentExtensions.toInstant(`${monday.value}T00:00`)!,
    to: TashkentExtensions.toInstant(`${shift(monday.value, WeekLength)}T00:00`)!,
  }));
  const { plans, isReading, hasFailed, retry } = useWeekPlans(() => range.value);
  const plansByDate = computed(() => {
    const byDate = new Map<string, ScheduleModel[]>();
    for (const plan of [...plans.value].sort((a, b) => Date.parse(a.scheduledAt) - Date.parse(b.scheduledAt))) {
      const date = dateOf(plan.scheduledAt);
      const day = byDate.get(date);
      if (day) day.push(plan);
      else byDate.set(date, [plan]);
    }
    return byDate;
  });
  const days = computed<PlanDay[]>(() =>
    Array.from({ length: WeekLength }, (_, index) => {
      const date = shift(monday.value, index);
      return { date, plans: plansByDate.value.get(date) ?? [] };
    }),
  );
  /** The plans of the shown week, earliest first. */
  const weekPlans = computed(() => days.value.flatMap((day) => day.plans));

  /** Turns to the week a plan is due in. */
  function show({ scheduledAt }: ScheduleModel): void {
    const date = dateOf(scheduledAt);
    if (!date) return;
    const distance = Date.parse(mondayOf(date)) - Date.parse(mondayOf(today.value));
    offset.value = Math.round(distance / (WeekLength * DayMs));
  }

  return { today, offset, days, plans, weekPlans, isReading, hasFailed, retry, show };
}
