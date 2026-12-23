import { onScopeDispose, ref, shallowRef } from 'vue';
import { notifyError } from '@ocharomarketing/connect/Feedback';

import type { MetricCacheModel } from '../../domain/marketing';
import { resultsApi } from '../../integration/results';
import { useMarketingWorkspace } from '../common';

/** Manages the saved metrics of every published plan, read at once. */
export function useSavedMetrics() {
  const desk = useMarketingWorkspace();
  /** The saved metrics by plan, `null` until the first good read. */
  const caches = shallowRef<ReadonlyMap<string, MetricCacheModel> | null>(null);
  const isLoading = ref(false);
  /** Whether the last read failed. */
  const hasFailed = ref(false);
  const abort = new AbortController();
  onScopeDispose(() => abort.abort());

  /** Reads the saved metrics; the last good ones stay when a later read fails. */
  async function load(): Promise<void> {
    if (isLoading.value) return;
    isLoading.value = true;
    const result = await resultsApi.getMetricCaches(abort.signal);
    if (abort.signal.aborted) return;
    isLoading.value = false;
    hasFailed.value = !result.ok;
    if (result.ok) caches.value = new Map(result.value.map((cache) => [cache.scheduleId, cache]));
    else notifyError(desk.failureMessage(result.failure));
  }

  return { caches, isLoading, hasFailed, load };
}
