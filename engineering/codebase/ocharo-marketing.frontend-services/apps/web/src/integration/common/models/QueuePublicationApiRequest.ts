/** Binds explicit consent to the reviewed post, destination and time. */
export interface QueuePublicationApiRequest {
  expectedDraftRevision: number;
  connectionId: string;
  expectedConnectionRevision: number;
  /** The time the person saw; a plan that stands at another one is not queued. */
  expectedScheduledAt: string;
  operationId: string;
}
