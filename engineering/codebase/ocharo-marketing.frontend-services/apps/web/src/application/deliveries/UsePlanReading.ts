import { computed, onScopeDispose, ref, shallowRef } from 'vue';

import type { ScheduleModel } from '../../domain/marketing';
import { deliveriesApi } from '../../integration/deliveries';
import { useMarketingWorkspace } from '../common';
import type { PlanRange } from './PlanRangeExtensions';

/** @internal The API's largest page. */
const PageSize = 100;

/** Manages the plans a view knows: the desk's, and those of the stretch it leaves out, `null` when it leaves none. */
export function usePlanReading(gap: () => PlanRange | null, isEnough: (nearest: readonly ScheduleModel[]) => boolean) {
  const desk = useMarketingWorkspace();
  const listed = computed(() => desk.workspace.value?.schedules ?? []);
  const read = shallowRef<readonly ScheduleModel[]>([]);
  const isReading = ref(false);
  const hasFailed = ref(false);
  let controller: AbortController | undefined;
  onScopeDispose(() => controller?.abort());
  /** Every known plan once; the desk's copy is the newer one. */
  const plans = computed(() => [
    ...new Map([...read.value, ...listed.value].map((plan) => [plan.id, plan] as const)).values(),
  ]);

  /** Reads the pages of the stretch, the nearest plans before the middle ones, as the API answers the latest first. */
  async function readPages(range: PlanRange, signal: AbortSignal): Promise<readonly ScheduleModel[] | null> {
    const readPage = (pageNumber: number) =>
      deliveriesApi.getSchedulePage({ ...range, pageNumber, pageSize: PageSize }, signal);
    const latest = await readPage(1);
    if (!latest.ok) return null;
    const nearest: ScheduleModel[] = [];
    for (let page = Math.ceil(latest.value.totalCount / PageSize); page > 1 && !isEnough(nearest); page--) {
      const next = await readPage(page);
      if (!next.ok) return null;
      nearest.push(...next.value.items);
    }
    return [...latest.value.items, ...nearest];
  }

  /** Reads what the desk leaves out; a newer read replaces this one. */
  async function load(): Promise<void> {
    controller?.abort();
    controller = new AbortController();
    const { signal } = controller;
    const range = gap();
    hasFailed.value = false;
    isReading.value = range !== null;
    if (!range) return;
    const found = await readPages(range, signal);
    if (signal.aborted) return;
    isReading.value = false;
    hasFailed.value = found === null;
    if (found) read.value = found;
  }

  return { plans, listed, isReading, hasFailed, load };
}
