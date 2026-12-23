/** Defines the way a visitor asked to be answered. */
export const InquiryContactMethod = {
  /** Refers to an answer by email. */
  Email: 'email',
  /** Refers to an answer on Telegram. */
  Telegram: 'telegram',
  /** Refers to an answer by phone. */
  Phone: 'phone',
} as const;

export type InquiryContactMethod = (typeof InquiryContactMethod)[keyof typeof InquiryContactMethod];

/** Maps each contact method to its name. */
export const InquiryContactMethodLabels: Readonly<Record<InquiryContactMethod, string>> = {
  [InquiryContactMethod.Email]: 'Email',
  [InquiryContactMethod.Telegram]: 'Telegram',
  [InquiryContactMethod.Phone]: 'Phone',
};
