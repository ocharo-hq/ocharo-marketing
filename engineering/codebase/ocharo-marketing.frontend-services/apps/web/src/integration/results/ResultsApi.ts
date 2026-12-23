import { createApiClient } from '@wod-sdk-beta/fe/foundation/http';
import { integrationFetch } from '@ocharomarketing/connect';

import type { MetricCacheModel } from '../../domain/marketing';
import { MarketingEnvelope } from '../common/MarketingApi';
import { MarketingDecoders } from '../common/MarketingDecoders';

/** Creates the results endpoints; none of them contacts a channel. */
export function createResultsApi(fetchImplementation: typeof fetch = integrationFetch) {
  const client = createApiClient({ envelope: MarketingEnvelope, retry: false, fetch: fetchImplementation });
  return {
    /** Reads the saved metrics of the latest published plans at once (`GET operations/metrics`). */
    getMetricCaches(signal?: AbortSignal) {
      return client.get<MetricCacheModel[]>('/api/marketing/operations/metrics', {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.metricCaches, value),
      });
    },
  } as const;
}

/** The live results endpoints. */
export const resultsApi = createResultsApi();
