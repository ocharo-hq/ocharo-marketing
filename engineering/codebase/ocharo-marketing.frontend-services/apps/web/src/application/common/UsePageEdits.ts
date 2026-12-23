import { computed, inject, onScopeDispose, provide, shallowReactive, type ComputedRef, type InjectionKey } from 'vue';

/** Defines what a routed page offers the panels that hold typed text. */
export interface PageEdits {
  /** Adds one panel's unsaved state for as long as the calling scope lives. */
  readonly track: (isDirty: () => boolean) => void;
  /** Asks before an act on the page drops typed text; resolves `false` to keep it. */
  readonly confirmDiscard: () => Promise<boolean>;
}

/** @internal Reaches the hosting page's unsaved state. */
const PageEditsKey: InjectionKey<PageEdits> = Symbol('PageEdits');

/** Manages the panels' unsaved text of one page; the result feeds the page's one `UnsavedChangesGuard`. */
export function providePageEdits(confirmDiscard: () => Promise<boolean>): ComputedRef<boolean> {
  const sources = shallowReactive(new Set<() => boolean>());
  provide(PageEditsKey, {
    confirmDiscard,
    track(isDirty) {
      sources.add(isDirty);
      onScopeDispose(() => sources.delete(isDirty));
    },
  });
  return computed(() => [...sources].some((isDirty) => isDirty()));
}

/** Manages one panel's unsaved text on its page; with no page to ask, an act that would drop text is refused. */
export function usePageEdits(isDirty: () => boolean): Pick<PageEdits, 'confirmDiscard'> {
  const page = inject(PageEditsKey, null);
  page?.track(isDirty);
  return { confirmDiscard: page?.confirmDiscard ?? (() => Promise.resolve(false)) };
}
