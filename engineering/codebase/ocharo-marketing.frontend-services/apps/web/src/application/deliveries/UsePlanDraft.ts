import { computed, onScopeDispose, shallowRef, watch } from 'vue';

import type { DraftModel, ScheduleModel } from '../../domain/marketing';
import { deliveriesApi } from '../../integration/deliveries';
import { useMarketingWorkspace } from '../common';

/** Manages the post of one plan: the desk's copy, or the API's for one the desk does not list. */
export function usePlanDraft(plan: () => ScheduleModel) {
  const desk = useMarketingWorkspace();
  const listed = computed(() => desk.workspace.value?.drafts.find((item) => item.id === plan().draftId));
  /** The unlisted post, `null` once it proved to be gone. */
  const read = shallowRef<DraftModel | null>();
  let controller: AbortController | undefined;
  onScopeDispose(() => controller?.abort());

  /** Reads an unlisted post; the last known one stays when a read fails. */
  async function load(): Promise<void> {
    controller?.abort();
    if (listed.value) return;
    controller = new AbortController();
    const { signal } = controller;
    const id = plan().draftId;
    if (read.value?.id !== id) read.value = undefined;
    const result = await deliveriesApi.getDraft(id, signal);
    if (signal.aborted) return;
    if (result.ok) read.value = result.value;
    else if (result.failure.status === 404) read.value = null;
  }

  watch([() => plan().draftId, desk.workspace], () => void load(), { immediate: true });
  /** The post: `null` when it is gone, `undefined` while nobody knows. */
  return computed(() => listed.value ?? read.value);
}
