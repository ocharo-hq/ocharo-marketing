import { InertPillVariant } from '@wod-sdk-beta/fe/presentation/display';

import { DeliveryState } from '../../domain/marketing';

/** Defines the display for what happened to a planned post. */
export interface DeliveryStateDisplay {
  readonly label: string;
  readonly variant: InertPillVariant;
  readonly description: string;
  readonly showsReason?: boolean;
}

/** The English source of who may act on a delivery. */
export const DeliveryApproversOnly = 'Only people with approval access can queue, cancel or settle a delivery.';

/** The English source of a delivery whose last act brought no answer. */
export const UnheardDescription =
  'No answer came back to the last act on this delivery, so it may be done already. Check the status before you act or post by hand.';

/** Maps each delivery state to its display. */
export const DeliveryStateDisplays: Readonly<Record<DeliveryState, DeliveryStateDisplay>> = {
  [DeliveryState.Planned]: {
    label: 'Planned',
    variant: InertPillVariant.Neutral,
    description: 'Nobody has authorized this delivery yet, so it will not go out by itself.',
  },
  [DeliveryState.Overdue]: {
    label: 'Overdue',
    variant: InertPillVariant.Warning,
    description:
      'The time passed and no delivery was authorized, so nothing was sent. Record a post made by hand in Results.',
  },
  [DeliveryState.Queued]: {
    label: 'Queued',
    variant: InertPillVariant.Info,
    description: 'The delivery is authorized. The post goes out at its time.',
  },
  [DeliveryState.Retrying]: {
    label: 'Retrying',
    variant: InertPillVariant.Warning,
    description: 'Nothing was sent yet. The next attempt runs by itself.',
    showsReason: true,
  },
  [DeliveryState.Sending]: {
    label: 'Sending',
    variant: InertPillVariant.Info,
    description: 'The post is on its way to the channel.',
  },
  [DeliveryState.Published]: {
    label: 'Published',
    variant: InertPillVariant.Success,
    description: 'The channel confirmed the post.',
  },
  [DeliveryState.ConfirmedSent]: {
    label: 'Confirmed sent',
    variant: InertPillVariant.Success,
    description: 'An operator checked the channel and found the post.',
  },
  [DeliveryState.Held]: {
    label: 'Held',
    variant: InertPillVariant.Warning,
    description: 'Nothing was sent and nothing will be until the post is queued again.',
    showsReason: true,
  },
  [DeliveryState.ConfirmedNotSent]: {
    label: 'Confirmed not sent',
    variant: InertPillVariant.Warning,
    description: 'An operator checked the channel and found no post. Nothing is sent until it is queued again.',
  },
  [DeliveryState.Failed]: {
    label: 'Failed',
    variant: InertPillVariant.Danger,
    description: 'The channel refused the post. Fix the cause, then create a new plan.',
    showsReason: true,
  },
  [DeliveryState.Unknown]: {
    label: 'Outcome unknown',
    variant: InertPillVariant.Danger,
    description: 'The post may or may not be on the channel. Check the channel, then settle it here.',
    showsReason: true,
  },
  [DeliveryState.Cancelled]: {
    label: 'Cancelled',
    variant: InertPillVariant.Neutral,
    description: 'The plan was cancelled before anything was sent.',
  },
};
