/** Defines what an operator found in the channel's history. */
export const ConfirmedOutcomeType = {
  /** Refers to a post that is on the channel. */
  Sent: 'sent',
  /** Refers to a post that never reached the channel. */
  NotSent: 'not-sent',
} as const;

export type ConfirmedOutcomeType = (typeof ConfirmedOutcomeType)[keyof typeof ConfirmedOutcomeType];
