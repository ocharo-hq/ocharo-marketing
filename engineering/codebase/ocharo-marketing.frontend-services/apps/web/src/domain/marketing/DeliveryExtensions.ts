import { ChannelType } from './enums/ChannelType';
import { ConfirmedOutcomeType } from './enums/ConfirmedOutcomeType';
import { DeliveryState } from './enums/DeliveryState';
import { PublicationPhase } from './enums/PublicationPhase';
import { PublicationStatus } from './enums/PublicationStatus';
import type { DraftModel } from './models/DraftModel';
import type { PublicationAttemptModel } from './models/PublicationAttemptModel';
import type { PublicationOperationModel } from './models/PublicationOperationModel';
import type { ScheduleModel } from './models/ScheduleModel';
import type { WorkspaceModel } from './models/WorkspaceModel';

/** @internal The channels a post can go out to by itself. */
const AutomaticChannels: readonly string[] = [ChannelType.Telegram, ChannelType.X];
/** @internal The statuses of a plan, and of its delivery, that nothing was sent for. */
const MovablePlans: readonly string[] = ['planned', PublicationStatus.Queued];
const MovableDeliveries: readonly string[] = [PublicationStatus.Queued, PublicationStatus.Held];
/** @internal One minute (ms). */
const MinuteMs = 60 * 1000;
/** @internal The state of a plan or a delivery that carries no finer phase. */
const StatusStates: Readonly<Record<string, DeliveryState>> = {
  [PublicationStatus.Queued]: DeliveryState.Queued,
  [PublicationStatus.Running]: DeliveryState.Sending,
  [PublicationStatus.Held]: DeliveryState.Held,
  [PublicationStatus.Published]: DeliveryState.Published,
  [PublicationStatus.Failed]: DeliveryState.Failed,
  [PublicationStatus.Unknown]: DeliveryState.Unknown,
  [PublicationStatus.Cancelled]: DeliveryState.Cancelled,
};
/** @internal The state each finer phase of a delivery shows. */
const PhaseStates: Readonly<Record<string, DeliveryState>> = {
  [PublicationPhase.RetryScheduled]: DeliveryState.Retrying,
  [PublicationPhase.ConfirmedSent]: DeliveryState.ConfirmedSent,
  [PublicationPhase.ConfirmedNotSent]: DeliveryState.ConfirmedNotSent,
};

/** @internal Names a length of time in whole hours, or in minutes when it has none. */
function durationLabel(minutes: number): string {
  if (minutes % 60) return `${minutes} minutes`;
  return minutes === 60 ? '1 hour' : `${minutes / 60} hours`;
}

/** Extends a plan with what happened to its delivery and what may happen next. */
export const DeliveryExtensions = {
  /** Finds the delivery of a plan; `undefined` before one was queued. */
  operationOf(workspace: WorkspaceModel | null, planId: string): PublicationOperationModel | undefined {
    return workspace?.publicationOperations?.find((item) => item.scheduleId === planId);
  },

  /** Whether a post due at `dueAt` goes out as soon as it is queued. */
  isPastDue(dueAt: string, now: number): boolean {
    return Date.parse(dueAt) <= now;
  },

  /** Resolves what happened to a delivery. */
  stateOfOperation(operation: PublicationOperationModel): DeliveryState {
    return PhaseStates[operation.phase] ?? StatusStates[operation.status] ?? DeliveryState.Unknown;
  },

  /** Resolves where an earlier delivery of a plan ended. */
  stateOfAttempt(attempt: PublicationAttemptModel): DeliveryState {
    return attempt.receipt?.confirmation?.outcome === ConfirmedOutcomeType.NotSent
      ? DeliveryState.ConfirmedNotSent
      : (StatusStates[attempt.status] ?? DeliveryState.Unknown);
  },

  /** Resolves what happened to a plan; a plan that was never queued is overdue once its time passed. */
  stateOf(plan: ScheduleModel, operation: PublicationOperationModel | undefined, now: number): DeliveryState {
    if (operation) return DeliveryExtensions.stateOfOperation(operation);
    const state = StatusStates[plan.status];
    if (state) return state;
    return DeliveryExtensions.isPastDue(plan.scheduledAt, now) ? DeliveryState.Overdue : DeliveryState.Planned;
  },

  /** Whether a plan may be queued: for the first time, or again after a delivery that sent nothing. */
  canQueue(plan: ScheduleModel, operation: PublicationOperationModel | undefined): boolean {
    return operation ? operation.canQueueAgain : plan.status === 'planned';
  },

  /** Whether a plan may still go out at another time. */
  canMove(plan: ScheduleModel, operation: PublicationOperationModel | undefined): boolean {
    if (!MovablePlans.includes(plan.status)) return false;
    return !operation || (MovableDeliveries.includes(operation.status) && !operation.dispatchStartedAt);
  },

  /** Whether the saved receipt can be checked by a paid read of the account it was sent from. */
  canReadReceipt(workspace: WorkspaceModel | null, operation: PublicationOperationModel): boolean {
    const connection = workspace?.connections.find((item) => item.id === operation.connectionId);
    const { identity } = operation.snapshot;
    return (
      operation.canReconcile &&
      connection?.verificationStatus === 'verified' &&
      connection.capabilities.includes('public-metrics') &&
      connection.accountId === identity.accountId &&
      connection.destinationId === identity.destinationId &&
      connection.metricReadsEnabled === true &&
      workspace?.deliverySettings?.metricReadsEnabled === true
    );
  },

  /** Whether a post is known to have moved past the planned revision; an unlisted one proves nothing. */
  isChanged({ draftRevision }: ScheduleModel, draft: DraftModel | null | undefined): boolean {
    return draft !== undefined && draft?.revision !== draftRevision;
  },

  /** Lists why a plan cannot be queued now, `undefined` being a post nobody read; the API alone knows its limits. */
  blockers(
    workspace: WorkspaceModel | null,
    plan: ScheduleModel,
    draft: DraftModel | null | undefined,
    now: number = Date.now(),
  ): string[] {
    if (!workspace) return ['The desk has not loaded yet.'];
    const reasons: string[] = [];
    const operation = DeliveryExtensions.operationOf(workspace, plan.id);
    const connection = workspace.connections.find((item) => item.id === plan.channel && item.kind === 'social');
    if (!workspace.deliverySettings?.publishingEnabled)
      reasons.push('Automatic publishing is off. The plan stays for manual posting.');
    if (operation && !operation.canQueueAgain)
      reasons.push('This plan already has a delivery. Create a new plan to send the post again.');
    else if (plan.status !== 'planned') reasons.push('Only a plan that was not sent can join the queue.');
    if (draft === undefined)
      reasons.push('The post of this plan has not loaded yet. Check the status to read it again.');
    else if (DeliveryExtensions.isChanged(plan, draft) || draft?.approvedRevision !== plan.draftRevision)
      reasons.push('The planned revision is not the approved post any more. Create a new plan.');
    if (
      !connection ||
      connection.verificationStatus !== 'verified' ||
      !connection.accountId ||
      !connection.destinationId ||
      !connection.verifiedAt
    )
      reasons.push('The channel account and destination are not verified yet.');
    if (!connection?.executionEnabled) reasons.push('Sending to this channel is off.');
    if (draft && !connection?.capabilities.includes(draft.mediaIds.length ? 'photo' : 'text'))
      reasons.push('This channel account cannot take this kind of post.');
    if (!AutomaticChannels.includes(plan.channel)) reasons.push('This channel has no automatic delivery yet.');
    const isConfirmedUnsent = operation?.phase === PublicationPhase.ConfirmedNotSent;
    const lateness = isConfirmedUnsent ? (workspace.deliverySettings?.maximumLatenessMinutes ?? 0) : 0;
    if (!(Date.parse(plan.scheduledAt) > now - lateness * MinuteMs))
      reasons.push(
        lateness
          ? `The plan is more than ${durationLabel(lateness)} late. Create a new plan.`
          : 'The planned time has passed. Create a plan with a new time.',
      );
    return reasons;
  },

  /** Fingerprints everything an authorization covers; `null` while a part is missing. */
  reviewKey(
    workspace: WorkspaceModel | null,
    plan: ScheduleModel,
    draft: DraftModel | null | undefined,
  ): string | null {
    const connection = workspace?.connections.find((item) => item.id === plan.channel);
    if (!draft || !connection) return null;
    return JSON.stringify({
      plan,
      draft,
      connection,
      assets: draft.mediaIds.map((id) => workspace?.assets.find((item) => item.id === id)),
      settings: workspace?.deliverySettings,
    });
  },
} as const;
