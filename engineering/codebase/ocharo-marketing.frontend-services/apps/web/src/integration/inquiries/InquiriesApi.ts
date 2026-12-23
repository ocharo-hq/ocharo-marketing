import { createApiClient } from '@wod-sdk-beta/fe/foundation/http';
import { integrationFetch } from '@ocharomarketing/connect';

import type { InquiryActivityPageModel, InquiryModel, InquiryPageModel } from '../../domain/marketing';
import { MarketingEnvelope } from '../common/MarketingApi';
import { MarketingDecoders } from '../common/MarketingDecoders';
import { InquiryDecoders } from './InquiryDecoders';
import type { InquiryActivityApiRequest } from './models/InquiryActivityApiRequest';
import type { InquirySearchApiRequest } from './models/InquirySearchApiRequest';
import type { InquiryUpdateApiRequest } from './models/InquiryUpdateApiRequest';

/** Creates the enquiry endpoints; no write is ever sent twice. */
export function createInquiriesApi(fetchImplementation: typeof fetch = integrationFetch) {
  const client = createApiClient({ envelope: MarketingEnvelope, retry: false, fetch: fetchImplementation });
  const root = '/api/marketing/inquiries';
  return {
    /** Reads one page of the enquiries that match; the body keeps a phone number out of the address (`POST search`). */
    searchInquiries(request: InquirySearchApiRequest, signal?: AbortSignal) {
      return client.post<InquiryPageModel>(`${root}/search`, {
        body: request,
        signal,
        decode: (value) => MarketingDecoders.decode(InquiryDecoders.page, value),
      });
    },
    /** Reads one enquiry (`GET inquiries/{id}`). */
    getInquiry(id: string) {
      return client.get<InquiryModel>(`${root}/${encodeURIComponent(id)}`, {
        decode: (value) => MarketingDecoders.decode(InquiryDecoders.inquiry, value),
      });
    },
    /** Records an operator's follow-up; it sends nothing to the visitor (`PUT inquiries/{id}`). */
    updateInquiry(id: string, body: InquiryUpdateApiRequest) {
      return client.put<InquiryModel>(`${root}/${encodeURIComponent(id)}`, {
        body,
        decode: (value) => MarketingDecoders.decode(InquiryDecoders.inquiry, value),
      });
    },
    /** Reads one page of an enquiry's recorded follow-ups (`GET inquiries/{id}/activity`). */
    getActivity(id: string, request: InquiryActivityApiRequest, signal?: AbortSignal) {
      return client.get<InquiryActivityPageModel>(`${root}/${encodeURIComponent(id)}/activity`, {
        query: { ...request },
        signal,
        decode: (value) => MarketingDecoders.decode(InquiryDecoders.activityPage, value),
      });
    },
  } as const;
}

/** The live enquiry endpoints. */
export const inquiriesApi = createInquiriesApi();
