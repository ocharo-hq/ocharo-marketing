/** Defines what happened to one planned post, as its operator sees it. */
export const DeliveryState = {
  /** Refers to a plan nobody authorized yet, its time ahead. */
  Planned: 'planned',
  /** Refers to a plan whose time passed without an authorization. */
  Overdue: 'overdue',
  /** Refers to an authorized post waiting for its time. */
  Queued: 'queued',
  /** Refers to an unsent post waiting for its next attempt. */
  Retrying: 'retrying',
  /** Refers to a post on its way. */
  Sending: 'sending',
  /** Refers to a post the channel confirmed. */
  Published: 'published',
  /** Refers to a post an operator found on the channel. */
  ConfirmedSent: 'confirmedSent',
  /** Refers to an authorization that no longer stands; nothing was sent. */
  Held: 'held',
  /** Refers to a post an operator found missing from the channel. */
  ConfirmedNotSent: 'confirmedNotSent',
  /** Refers to a post the channel refused. */
  Failed: 'failed',
  /** Refers to a post nobody knows the outcome of. */
  Unknown: 'unknown',
  /** Refers to a plan withdrawn before it was sent. */
  Cancelled: 'cancelled',
} as const;

export type DeliveryState = (typeof DeliveryState)[keyof typeof DeliveryState];
