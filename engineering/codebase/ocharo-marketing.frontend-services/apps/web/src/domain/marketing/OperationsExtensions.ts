import { ChannelTypeLabels } from './enums/ChannelType';
import type { EngagementObservationModel } from './models/OperationsModels';

/** Human labels and same-source comparisons for operator-entered evidence. */
export const OperationsExtensions = {
  channels: ChannelTypeLabels as Readonly<Record<string, string>>,
  metrics: [
    { key: 'views', label: 'Views' },
    { key: 'reach', label: 'Reach' },
    { key: 'likes', label: 'Likes' },
    { key: 'comments', label: 'Comments' },
    { key: 'shares', label: 'Shares' },
    { key: 'saves', label: 'Saves' },
    { key: 'clicks', label: 'Link clicks' },
    { key: 'enquiries', label: 'Enquiries' },
    { key: 'orders', label: 'Orders' },
  ] as const,
  latest(values: EngagementObservationModel[]) {
    const sorted = [...values].sort(
      (a, b) =>
        b.observation.observedAt.localeCompare(a.observation.observedAt) || b.recordedAt.localeCompare(a.recordedAt),
    );
    const keys = new Set<string>();
    return sorted.filter((item) => {
      const key = JSON.stringify([item.observation.channel, item.observation.postUrl]);
      if (keys.has(key)) return false;
      keys.add(key);
      return true;
    });
  },
  previous(current: EngagementObservationModel, values: EngagementObservationModel[]) {
    return [...values]
      .filter(
        (item) =>
          item.observation.channel === current.observation.channel &&
          item.observation.postUrl === current.observation.postUrl &&
          item.observation.observedAt < current.observation.observedAt,
      )
      .sort((a, b) => b.observation.observedAt.localeCompare(a.observation.observedAt))[0];
  },
  deliveryMode(channel: string) {
    if (channel === 'telegram' || channel === 'x') return 'Send through a verified connection or export manually';
    if (channel === 'instagram' || channel === 'whatsapp') return 'Manual publishing; no verified automatic connection';
    return 'Ocharo editorial app; separate from social delivery';
  },
};
