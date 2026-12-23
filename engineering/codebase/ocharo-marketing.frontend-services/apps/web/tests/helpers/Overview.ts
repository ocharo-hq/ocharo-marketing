/** An operations overview as the API writes it, null values left out. */
export function overview(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    observedAt: '2026-10-07T06:00:00Z',
    weekStartsAt: '2026-10-04T19:00:00Z',
    weekEndsAt: '2026-10-11T19:00:00Z',
    timeZone: 'Asia/Tashkent',
    channels: [],
    workers: [],
    automation: { lastFillPlanned: 0 },
    delivery: {
      publishingEnabled: true,
      metricReadsEnabled: false,
      accountVerificationEnabled: true,
      maximumLatenessMinutes: 360,
    },
    approvedUnplanned: 0,
    queued: 0,
    running: 0,
    failed: 0,
    unknown: 0,
    held: 0,
    attentionPlans: [],
    attentionDeliveries: [],
    observations: [],
    providerObservations: [],
    observationCount: 0,
    ...overrides,
  };
}
