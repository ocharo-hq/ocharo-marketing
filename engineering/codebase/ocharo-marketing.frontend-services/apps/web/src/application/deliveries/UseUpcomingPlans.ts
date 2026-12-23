import { computed, watch } from 'vue';

import { DeliveryExtensions, PublicationStatus, type ScheduleModel } from '../../domain/marketing';
import { useMarketingWorkspace } from '../common';
import { useNow } from './UseNow';
import { PlanRangeExtensions } from './PlanRangeExtensions';
import { usePlanReading } from './UsePlanReading';

/** @internal The statuses of a plan that still goes out. */
const ComingStatuses: readonly string[] = ['planned', PublicationStatus.Queued];

/** Manages the next plans that still go out, the nearest first, even where the desk lists only later ones. */
export function useUpcomingPlans(count: number) {
  const desk = useMarketingWorkspace();
  const now = useNow();
  const { plans, listed, isReading, hasFailed, load } = usePlanReading(
    findGap,
    (nearest) => comingOf(nearest).length >= count,
  );
  const upcoming = computed(() =>
    comingOf(plans.value)
      .sort((a, b) => Date.parse(a.scheduledAt) - Date.parse(b.scheduledAt))
      .slice(0, count),
  );

  function findGap() {
    const listedAfter = desk.workspace.value?.coverage.schedulesAfter;
    if (!listedAfter) return null;
    const from = new Date().toISOString();
    return PlanRangeExtensions.unlisted({ from, to: new Date(Date.parse(listedAfter) + 1).toISOString() }, listedAfter);
  }

  function comingOf(known: readonly ScheduleModel[]): ScheduleModel[] {
    return known.filter(
      ({ status, scheduledAt }) =>
        ComingStatuses.includes(status) && !DeliveryExtensions.isPastDue(scheduledAt, now.value),
    );
  }

  watch(listed, () => void load(), { immediate: true });
  return { upcoming, isReading, hasFailed, retry: load };
}
