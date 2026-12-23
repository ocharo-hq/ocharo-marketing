import type { ChannelType } from '../enums/ChannelType';
import type { ScheduleStatus } from '../enums/ScheduleStatus';
import type { ChannelBreachModel } from './ChannelBreachModel';

/** Represents one planned post: its channel and its time. */
export interface ScheduleModel {
  /** The id value. */
  id: string;

  /** The draftId value. */
  draftId: string;

  /** The draftRevision value. */
  draftRevision: number;

  /** The title captured from the scheduled revision, absent on older plans. */
  draftTitle?: string | null;

  /** The channel value. */
  channel: ChannelType;

  /** The scheduledAt value. */
  scheduledAt: string;

  /** The status value. */
  status: ScheduleStatus;

  /** The message value. */
  message: string | null;

  /** The externalId value. */
  externalId: string | null;

  /** The limits of its channel the post breaks; only planning and moving answer them. */
  limitBreaches?: ChannelBreachModel[];
}
