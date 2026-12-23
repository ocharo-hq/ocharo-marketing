import type { PublicationStatus } from '../enums/PublicationStatus';
import type { PublicationAttemptModel } from './PublicationAttemptModel';
import type { PublicationSnapshotModel } from './PublicationSnapshotModel';
import type { ProviderReceiptModel } from './ProviderReceiptModel';
/** Records the frozen delivery intent and its actual outcome. */
export interface PublicationOperationModel {
  id: string;
  scheduleId: string;
  provider: string;
  connectionId: string;
  connectionRevision: number;
  status: PublicationStatus;
  phase: string;
  dueAt: string;
  authorizedAt: string;
  dispatchStartedAt: string | null;
  updatedAt: string;
  message: string | null;
  receipt: ProviderReceiptModel | null;
  snapshot: PublicationSnapshotModel;
  /** When an unsent post is tried again, `null` while no attempt waits. */
  nextAttemptAt: string | null;
  /** The plan's earlier deliveries, oldest first. */
  priorAttempts: PublicationAttemptModel[];
  canCancel: boolean;
  /** Whether an operator can settle the outcome by their own word. */
  canConfirm: boolean;
  /** Whether a new queue action can replace this delivery. */
  canQueueAgain: boolean;
  canReconcile: boolean;
  reconciliationMessage: string;
}
