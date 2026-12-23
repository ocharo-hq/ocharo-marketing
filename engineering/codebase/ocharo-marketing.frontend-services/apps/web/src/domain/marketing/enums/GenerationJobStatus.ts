/** Defines where the making of an image stands. */
export const GenerationJobStatus = {
  /** Refers to a job that has not started. */
  Queued: 'queued',
  /** Refers to a job a worker holds. */
  Running: 'running',
  /** Refers to a job whose images are in the library. */
  Completed: 'completed',
  /** Refers to a job that made nothing. */
  Failed: 'failed',
  /** Refers to a job that may have been paid for without a known result. */
  Unknown: 'unknown',
} as const;

export type GenerationJobStatus = (typeof GenerationJobStatus)[keyof typeof GenerationJobStatus];
