/** Defines how far an enquiry has been answered. */
export const InquiryStatus = {
  /** Refers to an enquiry nobody has answered. */
  New: 'new',
  /** Refers to an enquiry whose sender was contacted. */
  Contacted: 'contacted',
  /** Refers to an enquiry likely to become an order. */
  Qualified: 'qualified',
  /** Refers to an enquiry that needs nothing more. */
  Closed: 'closed',
} as const;

export type InquiryStatus = (typeof InquiryStatus)[keyof typeof InquiryStatus];

/** Maps each enquiry status to its name. */
export const InquiryStatusLabels: Readonly<Record<InquiryStatus, string>> = {
  [InquiryStatus.New]: 'New',
  [InquiryStatus.Contacted]: 'Contacted',
  [InquiryStatus.Qualified]: 'Qualified',
  [InquiryStatus.Closed]: 'Closed',
};
