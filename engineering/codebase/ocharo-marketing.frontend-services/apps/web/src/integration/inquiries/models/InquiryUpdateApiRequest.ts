import type { InquiryStatus } from '../../../domain/marketing';

/** Defines an operator's follow-up on an enquiry. */
export interface InquiryUpdateApiRequest {
  /** The revision the edits started from; another one answers 409. */
  readonly expectedRevision: number;
  readonly status: InquiryStatus;
  readonly note: string | null;
  readonly followUp: {
    readonly assignedTo: string | null;
    readonly followUpAt: string | null;
    readonly nextStep: string | null;
  };
}
