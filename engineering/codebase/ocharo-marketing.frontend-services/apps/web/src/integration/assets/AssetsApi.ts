import { createApiClient, type Page } from '@wod-sdk-beta/fe/foundation/http';
import { integrationFetch } from '@ocharomarketing/connect';

import type { AssetModel } from '../../domain/marketing';
import { MarketingEnvelope } from '../common/MarketingApi';
import { MarketingDecoders } from '../common/MarketingDecoders';
import type { AssetListApiRequest } from './models/AssetListApiRequest';

/** @internal Where the images live. */
const Root = '/api/marketing/assets';

/** Creates the image library's endpoints; no write is ever sent twice. */
export function createAssetsApi(fetchImplementation: typeof fetch = integrationFetch) {
  const client = createApiClient({ envelope: MarketingEnvelope, retry: false, fetch: fetchImplementation });

  /** Sends one act on an image and reads the image it became. */
  function act(id: string, action: string) {
    return client.post<AssetModel>(`${Root}/${encodeURIComponent(id)}/${action}`, {
      body: {},
      decode: (value) => MarketingDecoders.decode(MarketingDecoders.asset, value),
    });
  }

  return {
    /** Resolves the address of an image's original (`GET assets/{id}`). */
    assetUrl(id: string): string {
      return `${Root}/${encodeURIComponent(id)}`;
    },
    /** Reads one page of the images that match, the newest first (`GET assets`). */
    getAssetPage(request: AssetListApiRequest, signal?: AbortSignal) {
      return client.get<Page<AssetModel>>(Root, {
        query: { ...request },
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.assetPage, value),
      });
    },
    /** Takes an image off the library; refused while a record uses it (`POST assets/{id}/archive`). */
    archiveAsset(id: string) {
      return act(id, 'archive');
    },
    /** Brings an archived image back (`POST assets/{id}/restore`). */
    restoreAsset(id: string) {
      return act(id, 'restore');
    },
    /** Deletes an image no record names (`DELETE assets/{id}`). */
    deleteAsset(id: string) {
      return client.delete(`${Root}/${encodeURIComponent(id)}`, { response: 'empty' });
    },
  } as const;
}

/** The live image library endpoints. */
export const assetsApi = createAssetsApi();
