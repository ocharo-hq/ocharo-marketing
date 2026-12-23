/** Defines where a plan's delivery stands. */
export const PublicationStatus = {
  /** Refers to a delivery waiting for its time. */
  Queued: 'queued',
  /** Refers to a delivery a worker holds. */
  Running: 'running',
  /** Refers to a delivery whose authorization no longer stands; nothing was sent. */
  Held: 'held',
  /** Refers to a post known to be on the channel. */
  Published: 'published',
  /** Refers to a post the channel refused. */
  Failed: 'failed',
  /** Refers to a delivery whose outcome nobody can prove yet. */
  Unknown: 'unknown',
  /** Refers to a delivery withdrawn before it was sent. */
  Cancelled: 'cancelled',
} as const;

export type PublicationStatus = (typeof PublicationStatus)[keyof typeof PublicationStatus];
