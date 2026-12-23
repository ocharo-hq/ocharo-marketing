import { onScopeDispose, ref, shallowRef } from 'vue';
import { useVersionedForm } from '@ocharomarketing/connect/UseVersionedForm';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';

import type { ChannelStrategyModel, OperationsOverviewModel } from '../../domain/marketing';
import { useMarketingWorkspace } from '../common';

/** Manages the channel overview and the one channel plan being edited. */
export function useChannelPlan() {
  const desk = useMarketingWorkspace();
  const overview = shallowRef<OperationsOverviewModel | null>(null);
  const isLoading = ref(false);
  /** Why the overview could not be read, `null` while it is fine. */
  const failure = ref<string | null>(null);
  /** How many reads of the overview started; only the latest one is shown. */
  let startedReads = 0;
  const abort = new AbortController();
  onScopeDispose(() => abort.abort());
  const versioned = useVersionedForm<ChannelStrategyModel, ChannelStrategyModel>({
    toForm: (plan) => plan,
    async read(stored) {
      const result = await load();
      if (!result.ok) return result;
      const current = result.value.channels.find((item) => item.strategy.channel === stored.channel);
      return ResultExtensions.ok(current?.strategy ?? stored);
    },
    save: (plan) => desk.saveChannelStrategy(plan),
    // The desk reports every other refusal itself.
    onRefused(refusal) {
      if (refusal.status === 409) desk.error.value = desk.failureMessage(refusal);
    },
  });

  /** Reads the overview; the last good one stays when a later read fails. */
  async function load() {
    const own = ++startedReads;
    isLoading.value = true;
    failure.value = null;
    const result = await desk.getOperations(abort.signal);
    if (abort.signal.aborted || own !== startedReads) return result;
    isLoading.value = false;
    failure.value = result.ok ? null : desk.failureMessage(result.failure);
    if (result.ok) overview.value = result.value;
    else if (failure.value) desk.error.value = failure.value;
    return result;
  }

  /** Opens one channel's plan; unsaved edits of another keep it closed. */
  function edit(plan: ChannelStrategyModel): void {
    if (!versioned.isDirty.value && !versioned.isSaving.value) versioned.adopt(plan);
  }

  async function settle(isSaved: boolean): Promise<void> {
    if (!isSaved || abort.signal.aborted) return;
    desk.notice.value = 'Channel plan saved. It does not turn delivery on.';
    await load();
  }

  /** Saves the open plan and reports it. */
  async function save(): Promise<void> {
    await settle(await versioned.submit());
  }

  /** Saves the edits over the version saved elsewhere and reports it. */
  async function keepMine(): Promise<void> {
    await settle(await versioned.keepMine());
  }

  return { ...versioned, overview, isLoading, failure, load, edit, close: versioned.clear, save, keepMine };
}
