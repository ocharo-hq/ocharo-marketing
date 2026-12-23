import type { ConfirmedOutcomeType } from '../enums/ConfirmedOutcomeType';

/** Represents an operator's word on a delivery the channel could not prove. */
export interface ReceiptConfirmationModel {
  outcome: ConfirmedOutcomeType;
  /** The operator's Identity subject. */
  confirmedBy: string;
  confirmedAt: string;
  /** The post's address, `null` when the operator gave its id or found no post. */
  postUrl: string | null;
}
