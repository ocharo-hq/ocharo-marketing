import type { ReceiptConfirmationModel } from './ReceiptConfirmationModel';

/** Records server evidence used by the operator workflow. */
export interface ProviderReceiptModel {
  provider: string;
  stage: string;
  externalId: string;
  relatedIds: Record<string, string> | null;
  /** The operator's word on the outcome, `null` when the channel proved it. */
  confirmation: ReceiptConfirmationModel | null;
}
