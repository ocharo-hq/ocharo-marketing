import type { DraftModel } from './DraftModel';

/** Represents the draft a Studio review export became. */
export interface CreativeImportModel {
  /** The draft, `null` when an earlier import's draft is gone. */
  draft: DraftModel | null;
  /** Whether the export was imported before, so its first draft answers. */
  reused: boolean;
}
