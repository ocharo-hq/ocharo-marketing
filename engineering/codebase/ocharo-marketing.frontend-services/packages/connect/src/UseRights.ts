import { computed, type ComputedRef } from 'vue';

import { integrationSession } from './session';

/** Defines what the signed-in person may not do here; a refusal is `null` while they may. */
export interface PersonRights {
  readonly editRefusal: ComputedRef<string | null>;
  readonly approvalRefusal: ComputedRef<string | null>;
}

/** @internal The English source of why a viewer cannot act. */
const EditorsOnly = 'Only people with editing access can do this.';

/** @internal The English source of why an editor cannot approve. */
const ApproversOnly = 'Only people with approval access can do this.';

/** Provides access to what the signed-in person may not do; `approversOnly` says what takes approval access here. */
export function useRights(approversOnly = ApproversOnly): PersonRights {
  /** Reads a refusal; while nobody is signed in the session's own notice speaks. */
  const refusalOf = (right: 'canEdit' | 'canApprove', reason: string) =>
    computed(() => (integrationSession.value?.active && !integrationSession.value[right] ? reason : null));
  return {
    editRefusal: refusalOf('canEdit', EditorsOnly),
    approvalRefusal: refusalOf('canApprove', approversOnly),
  };
}
