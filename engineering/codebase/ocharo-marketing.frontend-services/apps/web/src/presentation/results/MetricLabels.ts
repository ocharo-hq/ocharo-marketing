/** @internal The English name of each metric a channel reports, by the channel's own word for it. */
const MetricLabels: Readonly<Record<string, string>> = {
  views: 'Views',
  impressions: 'Views',
  impression_count: 'Views',
  reach: 'Reach',
  engagement: 'Engagement',
  followers: 'Followers',
  likes: 'Likes',
  like_count: 'Likes',
  comments: 'Comments',
  replies: 'Replies',
  reply_count: 'Replies',
  reposts: 'Shares',
  retweet_count: 'Shares',
  quote_count: 'Quotes',
  saves: 'Saves',
  bookmark_count: 'Saves',
};

/** Names a metric; one nobody named yet keeps the channel's word. */
export function metricLabel(name: string): string {
  return Object.hasOwn(MetricLabels, name) ? MetricLabels[name]! : name;
}
