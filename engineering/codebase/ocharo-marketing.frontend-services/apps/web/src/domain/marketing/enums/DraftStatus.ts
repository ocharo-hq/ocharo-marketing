/** Defines whether the stored version of a post is reviewed. */
export const DraftStatus = {
  /** Refers to a post whose version nobody approved yet. */
  Draft: 'draft',
  /** Refers to a post whose stored version a person approved. */
  Approved: 'approved',
} as const;

export type DraftStatus = (typeof DraftStatus)[keyof typeof DraftStatus];
