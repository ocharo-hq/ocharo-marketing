import type { InquiryFollowUpStatus, InquiryStatus } from '../../../domain/marketing';

/** Defines which enquiries a page holds; an absent filter keeps every enquiry. */
export interface InquirySearchApiRequest {
  readonly status?: InquiryStatus;
  readonly followUp?: InquiryFollowUpStatus;
  /** The text a name, contact, message, piece, owner, note, next step or reference must hold. */
  readonly search?: string;
  readonly offset: number;
  /** The page's size, 100 at most. */
  readonly limit: number;
}
