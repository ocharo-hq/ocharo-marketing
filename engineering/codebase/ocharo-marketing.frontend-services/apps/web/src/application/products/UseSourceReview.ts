import { computed, onScopeDispose, ref, shallowRef } from 'vue';
import { useVersionedForm } from '@ocharomarketing/connect/UseVersionedForm';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';

import type { SourceAnalysisModel } from '../../domain/marketing';
import { useMarketingWorkspace } from '../common';

/** @internal Reads the wording a record holds on the server. */
function wordingOf(record: SourceAnalysisModel): string {
  return record.reviewedText ?? record.suggestedText ?? '';
}

/** Manages the saved image analyses and the wording a person reviews of one; `report` tells a refusal. */
export function useSourceReview(report: (message: string) => void) {
  const desk = useMarketingWorkspace();
  const records = shallowRef<readonly SourceAnalysisModel[]>([]);
  const isLoading = ref(false);
  const hasRead = ref(false);
  const hasFailed = ref(false);
  let controller: AbortController | undefined;
  let startedReads = 0;
  onScopeDispose(() => {
    startedReads++;
    controller?.abort();
  });
  const versioned = useVersionedForm<{ text: string }, SourceAnalysisModel>({
    toForm: (record) => ({ text: wordingOf(record) }),
    async read(record) {
      const result = await load();
      return result.ok ? ResultExtensions.ok(result.value.find(({ id }) => id === record.id) ?? record) : result;
    },
    save: ({ text }, record) => desk.reviewSourceAnalysis(record.id, record.revision, text),
    // The desk reports every other refusal itself.
    onRefused(failure) {
      if (failure.status === 409) report(desk.failureMessage(failure));
    },
  });
  const { saved, form, conflict, isDirty } = versioned;
  /** The opened record as the last read answered it. */
  const selected = computed(() => records.value.find(({ id }) => id === saved.value?.id));
  /** The wording on screen. */
  const text = computed({
    get: () => form.value?.text ?? '',
    set: (typed) => form.value && (form.value.text = typed),
  });
  /** The wording someone else saved meanwhile. */
  const theirs = computed(() => (conflict.value ? wordingOf(conflict.value) : ''));

  /** Reads the saved analyses, never a provider; typed wording stays, an untouched editor follows them. */
  async function load() {
    controller?.abort();
    controller = new AbortController();
    const own = ++startedReads;
    isLoading.value = true;
    const result = await desk.getSourceAnalyses(controller.signal);
    if (own !== startedReads) return result;
    isLoading.value = false;
    if (result.ok) {
      records.value = result.value;
      hasRead.value = true;
      hasFailed.value = false;
      follow();
    } else if (result.failure.code !== 'cancelled') {
      hasFailed.value = true;
      report(desk.failureMessage(result.failure));
    }
    return result;
  }

  /** Brings the opened record up to the last read; the first one opens by itself. */
  function follow(): void {
    if (!saved.value) {
      if (records.value[0]) versioned.adopt(records.value[0]);
      return;
    }
    if (selected.value && !versioned.isSaving.value) versioned.receive(selected.value);
  }

  /** Runs one save and reads the records again; a version nobody has to choose about is told and shown. */
  async function settle(send: () => Promise<boolean>): Promise<void> {
    const record = saved.value;
    if (await send()) await load();
    else if (!conflict.value && saved.value !== record)
      report('Someone else saved this text. Theirs is shown now; check it again.');
  }

  return {
    records,
    selected,
    text,
    theirs,
    isDirty,
    isSaving: versioned.isSaving,
    hasConflict: computed(() => conflict.value !== null),
    isLoading,
    hasRead,
    hasFailed,
    load,
    open: versioned.adopt,
    save: () => settle(versioned.submit),
    /** Saves the wording over the version someone else saved. */
    keepMine: () => settle(versioned.keepMine),
    takeTheirs: versioned.takeTheirs,
  };
}
