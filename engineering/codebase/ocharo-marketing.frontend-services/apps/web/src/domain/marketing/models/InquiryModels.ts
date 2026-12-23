import type { InquiryContactMethod } from '../enums/InquiryContactMethod';
import type { InquiryStatus } from '../enums/InquiryStatus';

/** Represents a visitor's enquiry and where its follow-up stands. */
export interface InquiryModel {
  id: string;
  name: string;
  contactMethod: InquiryContactMethod;
  contact: string;
  message: string;
  /** The public page the enquiry was sent from. */
  sourcePath: string;
  productId: string | null;
  /** Whether the catalogue could not confirm the piece when the enquiry came in. */
  isProductUnverified: boolean;
  createdAt: string;
  updatedAt: string | null;
  revision: number;
  status: InquiryStatus;
  note: string | null;
  assignedTo: string | null;
  followUpAt: string | null;
  nextStep: string | null;
}

/** Represents one page of the enquiries that match a search. */
export interface InquiryPageModel {
  /** How many enquiries match, beyond this page too. */
  total: number;
  offset: number;
  /** The instant follow-ups were judged due at. */
  observedAt: string;
  items: InquiryModel[];
}

/** Represents one recorded follow-up, as it left its enquiry. */
export interface InquiryActivityModel {
  revision: number;
  recordedAt: string;
  actor: string;
  status: InquiryStatus;
  note: string | null;
  assignedTo: string | null;
  followUpAt: string | null;
  nextStep: string | null;
}

/** Represents one page of an enquiry's recorded follow-ups, newest first. */
export interface InquiryActivityPageModel {
  total: number;
  items: InquiryActivityModel[];
  /** The revision the next page ends before, `null` after the oldest. */
  nextBeforeRevision: number | null;
}
