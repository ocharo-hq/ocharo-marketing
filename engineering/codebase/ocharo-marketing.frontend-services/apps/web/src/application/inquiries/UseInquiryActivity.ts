import type { MaybeRefOrGetter } from 'vue';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import { cursorPaging, useLoadMore } from '@wod-sdk-beta/fe/foundation/virtualization';

import type { InquiryActivityModel } from '../../domain/marketing';
import { inquiriesApi } from '../../integration/inquiries';
import { useMarketingWorkspace } from '../common';

/** Manages the recorded follow-ups of one enquiry, newest first. */
export function useInquiryActivity(id: () => string, list: MaybeRefOrGetter<HTMLElement | null>) {
  const desk = useMarketingWorkspace();
  return useLoadMore<InquiryActivityModel, number>({
    source: cursorPaging(async ({ cursor, limit, signal }) => {
      const request = cursor === null ? { limit } : { limit, beforeRevision: cursor };
      const result = await inquiriesApi.getActivity(id(), request, signal);
      if (!result.ok) {
        if (!signal.aborted) desk.error.value = desk.failureMessage(result.failure) || null;
        return result;
      }
      const { items, total, nextBeforeRevision } = result.value;
      return ResultExtensions.ok({ items, total, next: nextBeforeRevision });
    }),
    key: ({ revision }) => revision,
    list,
    query: id,
    isWindowed: false,
    refreshesOnFocus: false,
  });
}
