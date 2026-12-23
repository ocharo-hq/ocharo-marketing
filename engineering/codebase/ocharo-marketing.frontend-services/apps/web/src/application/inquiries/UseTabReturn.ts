import { useEventListener } from '@wod-sdk-beta/fe/foundation/dom';

/** @internal The state of a tab on screen. */
const VisibleState: DocumentVisibilityState = 'visible';

/** Manages the read a page repeats whenever its tab comes back on screen. */
export function useTabReturn(onReturn: () => void): void {
  useEventListener(
    'visibilitychange',
    () => {
      if (document.visibilityState === VisibleState) onReturn();
    },
    () => document,
  );
}
