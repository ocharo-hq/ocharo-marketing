/** Defines the delivery phases that change what an operator sees; the API names others too. */
export const PublicationPhase = {
  /** Refers to an unsent post waiting for its next attempt. */
  RetryScheduled: 'retry_scheduled',
  /** Refers to a post an operator found on the channel. */
  ConfirmedSent: 'confirmed_sent',
  /** Refers to a post an operator found missing from the channel. */
  ConfirmedNotSent: 'confirmed_not_sent',
} as const;

export type PublicationPhase = (typeof PublicationPhase)[keyof typeof PublicationPhase];
