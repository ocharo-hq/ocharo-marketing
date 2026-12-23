import { expect, it } from 'vitest';

import { metricLabel } from '../src/presentation/results/MetricLabels';

it('names a channel’s metric in English, and keeps a word nobody named yet', () => {
  expect(metricLabel('impression_count')).toBe('Views');
  expect(metricLabel('retweet_count')).toBe('Shares');
  expect(metricLabel('video_views')).toBe('video_views');
  expect(metricLabel('constructor')).toBe('constructor');
});
