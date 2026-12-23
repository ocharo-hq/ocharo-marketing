import type { ConfirmedOutcomeType } from '../../../domain/marketing';

/** Defines an operator's word on a delivery whose outcome is unknown. */
export interface ConfirmPublicationApiRequest {
  /** The delivery the operator checked. */
  readonly operationId: string;
  readonly outcome: ConfirmedOutcomeType;
  /** The post's address or id; required for a sent post. */
  readonly post?: string;
}
