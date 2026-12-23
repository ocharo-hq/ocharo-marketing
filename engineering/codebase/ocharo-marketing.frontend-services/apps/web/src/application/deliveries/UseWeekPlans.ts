import { computed, watch } from 'vue';

import { useMarketingWorkspace } from '../common';
import { PlanRangeExtensions, type PlanRange } from './PlanRangeExtensions';
import { usePlanReading } from './UsePlanReading';

/** Manages the plans the calendar knows: the desk's, and all of the shown week that the desk leaves out. */
export function useWeekPlans(range: () => PlanRange) {
  const desk = useMarketingWorkspace();
  const gap = computed(() => PlanRangeExtensions.unlisted(range(), desk.workspace.value?.coverage.schedulesAfter));
  const { plans, listed, isReading, hasFailed, load } = usePlanReading(
    () => gap.value,
    () => false,
  );
  watch([() => range().from, () => gap.value?.to, listed], () => void load(), { immediate: true });
  return { plans, isReading, hasFailed, retry: load };
}
