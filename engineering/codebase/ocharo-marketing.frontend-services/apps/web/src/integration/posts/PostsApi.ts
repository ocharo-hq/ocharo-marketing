import { createApiClient, type Page } from '@wod-sdk-beta/fe/foundation/http';
import { integrationFetch } from '@ocharomarketing/connect';

import type { CardRendererModel, DraftModel } from '../../domain/marketing';
import { MarketingEnvelope } from '../common/MarketingApi';
import { MarketingDecoders } from '../common/MarketingDecoders';
import type { DraftListApiRequest } from './models/DraftListApiRequest';

/** Creates the post endpoints; no write is ever sent twice. */
export function createPostsApi(fetchImplementation: typeof fetch = integrationFetch) {
  const client = createApiClient({ envelope: MarketingEnvelope, retry: false, fetch: fetchImplementation });
  const root = '/api/marketing';
  const drafts = `${root}/drafts`;

  /** Sends one act on a post and reads the post it became. */
  function act(id: string, action: string, body: object = {}) {
    return client.post<DraftModel>(`${drafts}/${encodeURIComponent(id)}/${action}`, {
      body,
      decode: (value) => MarketingDecoders.decode(MarketingDecoders.draft, value),
    });
  }

  return {
    /** Reads one page of the posts that match, the latest change first (`GET drafts`). */
    getDraftPage(request: DraftListApiRequest, signal?: AbortSignal) {
      return client.get<Page<DraftModel>>(drafts, {
        query: { ...request },
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.draftPage, value),
      });
    },
    /** Reads one post, archived or not, with the channel limits it breaks (`GET drafts/{id}`). */
    getDraft(id: string, signal?: AbortSignal) {
      return client.get<DraftModel>(`${drafts}/${encodeURIComponent(id)}`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.draft, value),
      });
    },
    /** Creates a new post from another one's stored revision (`POST drafts/{id}/duplicate`). */
    duplicateDraft(id: string, operationId: string) {
      return act(id, 'duplicate', { operationId });
    },
    /** Takes a post off the lists; refused while a plan needs it (`POST drafts/{id}/archive`). */
    archiveDraft(id: string) {
      return act(id, 'archive');
    },
    /** Brings an archived post back (`POST drafts/{id}/restore`). */
    restoreDraft(id: string) {
      return act(id, 'restore');
    },
    /** Deletes a post with its revisions; refused while a plan names it (`DELETE drafts/{id}`). */
    deleteDraft(id: string) {
      return client.delete(`${drafts}/${encodeURIComponent(id)}`, { response: 'empty' });
    },
    /** Reads whether the server can render cards now (`GET cards/renderer`). */
    getCardRenderer(signal?: AbortSignal) {
      return client.get<CardRendererModel>(`${root}/cards/renderer`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.cardRenderer, value),
      });
    },
  } as const;
}

/** The live post endpoints. */
export const postsApi = createPostsApi();
