/** Defines where a planned post stands. */
export const ScheduleStatus = {
  /** Refers to a plan nothing was authorized for. */
  Planned: 'planned',
  /** Refers to a plan whose delivery waits for its time. */
  Queued: 'queued',
  /** Refers to a plan whose delivery a worker holds. */
  Running: 'running',
  /** Refers to a plan whose post is on the channel. */
  Published: 'published',
  /** Refers to a plan whose post the channel refused. */
  Failed: 'failed',
  /** Refers to a plan whose outcome nobody can prove yet. */
  Unknown: 'unknown',
  /** Refers to a plan withdrawn before anything was sent. */
  Cancelled: 'cancelled',
} as const;

export type ScheduleStatus = (typeof ScheduleStatus)[keyof typeof ScheduleStatus];
