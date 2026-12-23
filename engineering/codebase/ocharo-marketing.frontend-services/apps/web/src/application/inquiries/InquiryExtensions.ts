import { InquiryFollowUpStatus, InquiryStatus, type InquiryModel } from '../../domain/marketing';

/** @internal Defines which filters of a list an enquiry alone can be judged by. */
interface InquiryListFilters {
  readonly status?: InquiryStatus;
  readonly followUp?: InquiryFollowUpStatus;
}

/** Extends an enquiry with the reads its page needs. */
export const InquiryExtensions = {
  /** @internal The public folders an enquiry can be sent from. */
  PublicPathRegex: /^\/(?:catalogue|atlas|wear|journal)\//,

  /** Writes an instant the way every form holds it; `null` for none. */
  toInstant(value: string | null): string | null {
    return value === null ? null : new Date(value).toISOString();
  },

  /** Whether an enquiry still belongs in a list narrowed by its status and follow-up; a search is not judged. */
  fits(inquiry: InquiryModel, { status, followUp }: InquiryListFilters, observedAt: string): boolean {
    if (status !== undefined && inquiry.status !== status) return false;
    if (followUp === undefined) return true;
    if (inquiry.status === InquiryStatus.Closed) return false;
    if (followUp === InquiryFollowUpStatus.Unassigned) return !inquiry.assignedTo?.trim();
    if (followUp === InquiryFollowUpStatus.Scheduled) return inquiry.followUpAt !== null;
    return InquiryExtensions.isDue(inquiry, observedAt);
  },

  /** Whether the follow-up's time has come by `observedAt`. */
  isDue({ followUpAt }: InquiryModel, observedAt: string | undefined): boolean {
    return followUpAt !== null && observedAt !== undefined && Date.parse(followUpAt) <= Date.parse(observedAt);
  },

  /** Resolves the public page the enquiry came from, `null` when it names none of the site's own. */
  sourceUrl({ sourcePath }: InquiryModel, siteUrl: string | undefined): string | null {
    if (!siteUrl || !InquiryExtensions.PublicPathRegex.test(sourcePath)) return null;
    return new URL(sourcePath, siteUrl).href;
  },
} as const;
