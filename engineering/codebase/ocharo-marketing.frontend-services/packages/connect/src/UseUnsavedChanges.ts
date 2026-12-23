import { computed, toValue, type ComputedRef, type MaybeRefOrGetter } from 'vue';

import { useConfirmation } from '@wod-sdk-beta/fe/foundation/hooks';

import { trackUnsavedWork } from './UnsavedWork';
import { useSharedBlocker } from './UseSharedBlocker';

/** Defines the state and answers of one editor's unsaved-changes question. */
export interface UnsavedChangesControls {
  /** Whether the question is open. */
  readonly isAsking: ComputedRef<boolean>;
  /** Keeps the edits and drops what was held. */
  readonly stay: () => void;
  /** Runs what was held; the edits are lost. */
  readonly discard: () => void;
  /** Asks before an in-page act drops the edits; resolves `true` at once when nothing is unsaved. */
  readonly confirmDiscard: () => Promise<boolean>;
}

/** Manages an editor's unsaved edits: holds each navigation that leaves the page, the unload and sign-out. */
export function useUnsavedChanges(isDirty: MaybeRefOrGetter<boolean>): UnsavedChangesControls {
  const blocker = useSharedBlocker(isDirty);
  const { request, confirm, accept, cancel } = useConfirmation<true>();
  trackUnsavedWork(isDirty);

  const isAsking = computed(() => blocker.isHolding.value || request.value !== null);

  function stay(): void {
    blocker.stay();
    cancel();
  }

  function discard(): void {
    accept();
    blocker.leave();
  }

  function confirmDiscard(): Promise<boolean> {
    return toValue(isDirty) ? confirm(true) : Promise.resolve(true);
  }

  return { isAsking, stay, discard, confirmDiscard };
}
