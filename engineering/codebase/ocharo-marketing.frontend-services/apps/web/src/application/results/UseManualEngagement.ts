import { computed, onScopeDispose, reactive, ref, shallowRef } from 'vue';
import { deepEqual } from '@wod-sdk-beta/fe/foundation/collections';
import { notifyError } from '@ocharomarketing/connect/Feedback';
import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';

import { ChannelType, type EngagementObservationModel, type OperationsOverviewModel } from '../../domain/marketing';
import { OperationsExtensions } from '../../domain/marketing/OperationsExtensions';
import { useMarketingWorkspace } from '../common';

/** Names one count an observation carries. */
export type EngagementMetric = (typeof OperationsExtensions.metrics)[number]['key'];

/** @internal The answer to an identifier that already records other values. */
const ConflictStatus = 409;

/** @internal Creates an empty observation of a post published and read now. */
function emptyForm() {
  const now = TashkentExtensions.toWallTime(new Date());
  const counts = Object.fromEntries(OperationsExtensions.metrics.map(({ key }) => [key, ''])) as Record<
    EngagementMetric,
    string | number
  >;
  return {
    /** Names the observation, so a repeated save records it once. */
    id: crypto.randomUUID() as string,
    channel: ChannelType.Instagram as ChannelType,
    postUrl: '',
    title: '',
    scheduleId: '',
    publishedAt: now,
    observedAt: now,
    evidenceNote: '',
    ...counts,
  };
}

/** Manages the results an operator records by hand and the one being typed. */
export function useManualEngagement() {
  const desk = useMarketingWorkspace();
  const overview = shallowRef<OperationsOverviewModel | null>(null);
  const isLoading = ref(false);
  const isSaving = ref(false);
  const isOpen = ref(false);
  const form = reactive(emptyForm());
  const baseline = shallowRef({ ...form });
  const isDirty = computed(() => !deepEqual({ ...form }, baseline.value));
  const abort = new AbortController();
  onScopeDispose(() => abort.abort());

  function reset(prefilled: Partial<ReturnType<typeof emptyForm>> = {}): void {
    Object.assign(form, emptyForm(), prefilled);
    baseline.value = { ...form };
  }

  /** Reads the recorded results; the last good ones stay when a later read fails. */
  async function load(): Promise<void> {
    if (isLoading.value) return;
    isLoading.value = true;
    try {
      const result = await desk.getOperations(abort.signal);
      if (abort.signal.aborted) return;
      if (result.ok) overview.value = result.value;
      else notifyError(desk.failureMessage(result.failure));
    } finally {
      isLoading.value = false;
    }
  }

  /** Opens an empty form, or a new measurement of one recorded post. */
  function begin(item?: EngagementObservationModel): void {
    if (isDirty.value || isSaving.value) return;
    const post = item?.observation;
    reset(
      post && {
        channel: post.channel,
        postUrl: post.postUrl,
        title: post.title,
        scheduleId: post.scheduleId ?? '',
        publishedAt: TashkentExtensions.toWallTime(post.publishedAt),
      },
    );
    isOpen.value = true;
  }

  /** Closes the form; what was typed is dropped. */
  function close(): void {
    if (isSaving.value) return;
    reset();
    isOpen.value = false;
  }

  /** Records the observation; the form stays as typed until it is saved. */
  async function save(): Promise<void> {
    if (isSaving.value) return;
    const publishedAt = TashkentExtensions.toInstant(form.publishedAt);
    const observedAt = TashkentExtensions.toInstant(form.observedAt);
    if (!publishedAt || !observedAt) {
      notifyError('Fill in when the post was published and when you read its results.');
      return;
    }
    const counts = Object.fromEntries(
      OperationsExtensions.metrics.map(({ key }) => [key, form[key] === '' ? null : Number(form[key])]),
    ) as Record<EngagementMetric, number | null>;
    isSaving.value = true;
    try {
      const result = await desk.recordEngagement({
        ...counts,
        id: form.id,
        channel: form.channel,
        title: form.title.trim(),
        postUrl: form.postUrl.trim(),
        scheduleId: form.scheduleId || null,
        publishedAt,
        observedAt,
        evidenceNote: form.evidenceNote.trim(),
      });
      if (abort.signal.aborted) return;
      if (!result.ok) {
        // An earlier answer was lost after its values were stored: these become an observation of their own.
        if (result.failure.status === ConflictStatus) {
          form.id = crypto.randomUUID();
          await load();
        }
        return;
      }
      reset();
      isOpen.value = false;
      desk.notice.value = 'Observation saved. The channel’s own confirmation is unchanged.';
      await load();
    } finally {
      isSaving.value = false;
    }
  }

  return { overview, isLoading, isSaving, isOpen, form, isDirty, load, begin, close, save };
}
