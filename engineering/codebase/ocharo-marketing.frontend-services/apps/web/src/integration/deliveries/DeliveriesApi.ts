import { createApiClient, type Page } from '@wod-sdk-beta/fe/foundation/http';
import { integrationFetch } from '@ocharomarketing/connect';

import type { DraftModel, PublicationOperationModel, ScheduleModel } from '../../domain/marketing';
import { MarketingEnvelope } from '../common/MarketingApi';
import { MarketingDecoders } from '../common/MarketingDecoders';
import type { ConfirmPublicationApiRequest } from './models/ConfirmPublicationApiRequest';
import type { ScheduleListApiRequest } from './models/ScheduleListApiRequest';

/** Creates the delivery endpoints; no write is ever sent twice. */
export function createDeliveriesApi(fetchImplementation: typeof fetch = integrationFetch) {
  const client = createApiClient({ envelope: MarketingEnvelope, retry: false, fetch: fetchImplementation });
  const root = '/api/marketing';
  return {
    /** Reads one post with the channel limits it breaks. */
    getDraft(id: string, signal?: AbortSignal) {
      return client.get<DraftModel>(`${root}/drafts/${encodeURIComponent(id)}`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.draft, value),
      });
    },
    /** Reads one page of the plans due in a stretch of time, the latest first (`GET schedules`). */
    getSchedulePage(request: ScheduleListApiRequest, signal?: AbortSignal) {
      return client.get<Page<ScheduleModel>>(`${root}/schedules`, {
        query: { ...request },
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.schedulePage, value),
      });
    },
    /** Reads one plan, listed or not (`GET schedules/{id}`). */
    getSchedule(id: string, signal?: AbortSignal) {
      return client.get<ScheduleModel>(`${root}/schedules/${encodeURIComponent(id)}`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.schedule, value),
      });
    },
    /** Moves a plan that still stands at the time the person saw; an approver's act (`POST schedules/{id}/move`). */
    moveSchedule(id: string, scheduledAt: string, expectedScheduledAt: string) {
      return client.post<ScheduleModel>(`${root}/schedules/${encodeURIComponent(id)}/move`, {
        body: { scheduledAt, expectedScheduledAt },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.schedule, value),
      });
    },
    /** Withdraws a plan that still stands at the time the person saw (`POST schedules/{id}/cancel`). */
    cancelSchedule(id: string, expectedScheduledAt: string) {
      return client.post<ScheduleModel>(`${root}/schedules/${encodeURIComponent(id)}/cancel`, {
        body: { expectedScheduledAt },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.schedule, value),
      });
    },
    /** Settles a delivery nobody can prove by the operator's word; it sends nothing. */
    confirmPublication(scheduleId: string, body: ConfirmPublicationApiRequest) {
      return client.post<PublicationOperationModel>(
        `${root}/schedules/${encodeURIComponent(scheduleId)}/reconcile/confirm`,
        { body, decode: (value) => MarketingDecoders.decode(MarketingDecoders.publication, value) },
      );
    },
  } as const;
}

/** The live delivery endpoints. */
export const deliveriesApi = createDeliveriesApi();
