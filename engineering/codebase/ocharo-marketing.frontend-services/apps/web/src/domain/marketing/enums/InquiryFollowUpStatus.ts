/** Defines where an open enquiry's follow-up stands. */
export const InquiryFollowUpStatus = {
  /** Refers to a follow-up whose time has come. */
  Due: 'due',
  /** Refers to a follow-up with a time, due or not. */
  Scheduled: 'scheduled',
  /** Refers to an enquiry nobody owns. */
  Unassigned: 'unassigned',
} as const;

export type InquiryFollowUpStatus = (typeof InquiryFollowUpStatus)[keyof typeof InquiryFollowUpStatus];

/** Maps each follow-up status to its name. */
export const InquiryFollowUpStatusLabels: Readonly<Record<InquiryFollowUpStatus, string>> = {
  [InquiryFollowUpStatus.Due]: 'Due now',
  [InquiryFollowUpStatus.Scheduled]: 'Scheduled',
  [InquiryFollowUpStatus.Unassigned]: 'Unassigned',
};
