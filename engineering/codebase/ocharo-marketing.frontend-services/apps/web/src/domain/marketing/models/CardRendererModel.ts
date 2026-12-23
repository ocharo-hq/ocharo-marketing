/** Represents whether the server can render cards and the Atlas PDF. */
export interface CardRendererModel {
  isAvailable: boolean;
  /** Why it cannot; `null` when it can. */
  message: string | null;
}
