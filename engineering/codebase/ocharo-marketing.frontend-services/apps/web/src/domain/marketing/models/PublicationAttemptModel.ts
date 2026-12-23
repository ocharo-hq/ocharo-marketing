import type { PublicationStatus } from '../enums/PublicationStatus';
import type { ProviderReceiptModel } from './ProviderReceiptModel';

/** Represents an earlier delivery of a plan that a later queue action replaced; it left no post. */
export interface PublicationAttemptModel {
  operationId: string;
  status: PublicationStatus;
  authorizedAt: string;
  updatedAt: string;
  message: string | null;
  receipt: ProviderReceiptModel | null;
}
