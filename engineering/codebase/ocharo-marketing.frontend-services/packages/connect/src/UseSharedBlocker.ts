import { computed, onScopeDispose, shallowRef, toValue, watch } from 'vue';
import type { ComputedRef, MaybeRefOrGetter, ShallowRef } from 'vue';
import { useRouter, type Router } from 'vue-router';

import { RouteExtensions } from './RouteExtensions';

/** Defines one editor's part in the router's shared blocker. */
export interface SharedBlockerControls {
  /** Whether a held navigation waits for this editor's question. */
  readonly isHolding: ComputedRef<boolean>;
  /** Drops the navigation this editor holds. */
  readonly stay: () => void;
  /** Runs the navigation this editor holds, asking no other editor again. */
  readonly leave: () => void;
}

/** @internal One editor registered with a blocker. */
interface Editor {
  readonly isDirty: MaybeRefOrGetter<boolean>;
}

/** @internal Represents one navigation that waits for an answer. */
interface HeldMove {
  readonly target: string;
  /** How far the browser's Back or Forward went; 0 for any other navigation. */
  readonly delta: number;
  /** The editor that asks about it. */
  readonly asker: Editor;
}

/** @internal The one blocker of a router: its editors and the navigation it holds. */
interface Blocker {
  readonly editors: Set<Editor>;
  readonly held: ShallowRef<HeldMove | null>;
  readonly leave: () => void;
  readonly remove: () => void;
}

/** @internal Each router's blocker, for as long as an editor uses it. */
const blockers = new WeakMap<Router, Blocker>();

/** @internal Guards the router's navigations for every editor at once. */
function createBlocker(router: Router): Blocker {
  const editors = new Set<Editor>();
  const held: Blocker['held'] = shallowRef(null);
  let released: string | null = null;
  /** The last step the browser's own buttons made; the guard hears of it right after. */
  let step: { readonly from: string; readonly to: string; readonly delta: number } | null = null;

  const unlisten = router.options.history.listen((to, from, { delta }) => (step = { from, to, delta }));
  const unguard = router.beforeEach((to, from) => {
    const isStep = step?.to === to.fullPath && step.from === from.fullPath;
    const delta = isStep ? step!.delta : 0;
    step = null;
    if (to.fullPath === released || RouteExtensions.pageKey(to) === RouteExtensions.pageKey(from)) return true;
    const asker = [...editors].find((editor) => toValue(editor.isDirty));
    held.value = asker ? { target: to.fullPath, delta, asker } : null;
    return !asker;
  });
  const unsettle = router.afterEach((to) => {
    if (to.fullPath === released) released = null;
  });

  function leave(): void {
    if (!held.value) return;
    const { target, delta } = held.value;
    held.value = null;
    released = target;
    // A step back stays a step back, or the next Back would return to the editor.
    if (delta) router.go(delta);
    else void router.push(target);
  }

  return {
    editors,
    held,
    leave,
    remove() {
      unlisten();
      unguard();
      unsettle();
    },
  };
}

/** @internal Asks the browser to confirm an unload. */
function holdUnload(event: BeforeUnloadEvent): void {
  event.preventDefault();
  event.returnValue = true;
}

/** Manages an editor's hold on navigation and unload; all editors on one router share one blocker. */
export function useSharedBlocker(isDirty: MaybeRefOrGetter<boolean>): SharedBlockerControls {
  const router = useRouter();
  const blocker = blockers.get(router) ?? createBlocker(router);
  blockers.set(router, blocker);
  const editor: Editor = { isDirty };
  blocker.editors.add(editor);

  const isHolding = computed(() => blocker.held.value?.asker === editor);

  onScopeDispose(() => {
    blocker.editors.delete(editor);
    if (isHolding.value) blocker.held.value = null;
    if (blocker.editors.size > 0) return;
    blocker.remove();
    blockers.delete(router);
  });

  watch(
    () => toValue(isDirty),
    (dirty, _previous, onCleanup) => {
      if (!dirty) return;
      // One listener per editor: a saved editor must not lift another's hold.
      const listener = (event: BeforeUnloadEvent) => holdUnload(event);
      window.addEventListener('beforeunload', listener);
      onCleanup(() => window.removeEventListener('beforeunload', listener));
    },
    { immediate: true },
  );

  return {
    isHolding,
    stay: () => {
      if (isHolding.value) blocker.held.value = null;
    },
    leave: () => {
      if (isHolding.value) blocker.leave();
    },
  };
}
