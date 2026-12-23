/** @internal What the keyboard reaches. */
const ControlSelector = 'a[href], button, input, select, textarea, [tabindex]:not([tabindex="-1"])';

/** @internal Tells whether a control can take the focus now. */
function isReachable(control: HTMLElement): boolean {
  if (!control.isConnected || control.matches(':disabled') || control.closest('[inert], [hidden]')) return false;
  return control.checkVisibility?.({ visibilityProperty: true }) ?? true;
}

/** @internal Reads the control an act came from: a menu's row goes with its menu, so its button stands for it. */
function openerOf(element: Element): Element {
  return (
    (element.closest('[role="menu"]') &&
      document.querySelector('[aria-haspopup="menu"][aria-expanded="true"]:not([role="menuitem"])')) ??
    element
  );
}

/** Extends the page's focus with the place of a control that may go before the focus comes back to it. */
export const FocusExtensions = {
  /** Marks where an element stands; the call it returns gives a lost focus to the nearest control left there. */
  markPlace(element: Element): () => void {
    const opener = openerOf(element);
    const controls = [...document.querySelectorAll<HTMLElement>(ControlSelector)].filter(
      (control) => control === opener || !opener.contains(control),
    );
    const isBefore = (control: Element) =>
      Boolean(opener.compareDocumentPosition(control) & Node.DOCUMENT_POSITION_PRECEDING);
    const nearest = [...controls.filter((control) => !isBefore(control)), ...controls.filter(isBefore).reverse()];
    return () => {
      const active = document.activeElement;
      if (active && active !== document.body) return;
      nearest.find(isReachable)?.focus({ preventScroll: true });
    };
  },
} as const;
