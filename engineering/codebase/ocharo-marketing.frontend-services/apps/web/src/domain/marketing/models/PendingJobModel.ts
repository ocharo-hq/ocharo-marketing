import type { GenerationJobStatus } from '../enums/GenerationJobStatus';
import type { GenerationJobType } from '../enums/GenerationJobType';

/** Represents a card or image job that has not finished. */
export interface PendingJobModel {
  id: string;
  kind: GenerationJobType;
  /** Whether the job waits or runs. */
  status: GenerationJobStatus;
  createdAt: string;
}
