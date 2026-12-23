import { computed, shallowRef } from 'vue';

import type { ScheduleModel } from '../../domain/marketing';

/** Manages the listed plans while one is being authorized: it stays among them wherever somebody moved it. */
export function useHeldPlan(shown: () => readonly ScheduleModel[], known: () => readonly ScheduleModel[]) {
  /** The plan whose delivery is being authorized, `null` outside that. */
  const authorizing = shallowRef<ScheduleModel | null>(null);
  const plans = computed(() => {
    const listed = shown();
    const held = authorizing.value;
    if (!held || listed.some(({ id }) => id === held.id)) return listed;
    return [...listed, known().find(({ id }) => id === held.id) ?? held];
  });

  /** Keeps a plan listed while its authorization is open. */
  function hold(plan: ScheduleModel, isOpen: boolean): void {
    authorizing.value = isOpen ? plan : null;
  }

  return { plans, hold };
}
