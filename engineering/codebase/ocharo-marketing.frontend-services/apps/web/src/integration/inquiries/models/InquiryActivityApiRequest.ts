/** Defines which recorded follow-ups a page holds, newest first. */
export interface InquiryActivityApiRequest {
  readonly limit: number;
  /** The revision the page ends before; absent starts at the newest. */
  readonly beforeRevision?: number;
}
