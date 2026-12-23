import { computed, getCurrentScope, onScopeDispose, shallowReactive, toValue, type MaybeRefOrGetter } from 'vue';

/** @internal Every mounted editor's unsaved-or-saving state. */
const sources = shallowReactive(new Set<MaybeRefOrGetter<boolean>>());

/** Whether any mounted editor has unsaved edits or a save in flight. */
export const unsavedWork = computed(() => [...sources].some((source) => toValue(source)));

/** Holds the frame's sign-out while `active` is true, for as long as the calling scope lives. */
export function trackUnsavedWork(active: MaybeRefOrGetter<boolean>): void {
  sources.add(active);
  if (getCurrentScope()) onScopeDispose(() => sources.delete(active));
}
