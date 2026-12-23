import { onScopeDispose, ref, shallowRef } from 'vue';

import type { ScheduleModel } from '../../domain/marketing';
import { deliveriesApi } from '../../integration/deliveries';
import { useMarketingWorkspace } from '../common';

/** Manages the plan an address names: the desk's copy, or the API's for one the desk does not list. */
export function useLinkedPlan(id: string | null) {
  const desk = useMarketingWorkspace();
  const plan = shallowRef<ScheduleModel | null>(desk.workspace.value?.schedules.find((item) => item.id === id) ?? null);
  const isReading = ref(false);
  /** Whether no plan answers the address. */
  const isMissing = ref(false);
  const hasFailed = ref(false);
  const controller = new AbortController();
  onScopeDispose(() => controller.abort());

  /** Reads the plan. */
  async function load(): Promise<void> {
    if (!id || isReading.value) return;
    isReading.value = true;
    hasFailed.value = false;
    const result = await deliveriesApi.getSchedule(id, controller.signal);
    if (controller.signal.aborted) return;
    isReading.value = false;
    if (result.ok) plan.value = result.value;
    else if (result.failure.status === 404) isMissing.value = true;
    else hasFailed.value = true;
  }

  if (!plan.value) void load();
  return { plan, isReading, isMissing, hasFailed, retry: load };
}
