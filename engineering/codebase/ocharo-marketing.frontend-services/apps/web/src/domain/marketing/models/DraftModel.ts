import type { ChannelType } from '../enums/ChannelType';
import type { DraftStatus } from '../enums/DraftStatus';
import type { LocaleType } from '../enums/LocaleType';
import type { ChannelBreachModel } from './ChannelBreachModel';
import type { DraftCompositionModel } from './DraftCompositionModel';

/** Represents one saved post. */
export interface DraftModel {
  /** The id value. */
  id: string;

  /** The title value. */
  title: string;

  /** The productId value. */
  productId: string;

  /** The presetId value. */
  presetId: string;

  /** The locale value. */
  locale: LocaleType;

  /** The caption value. */
  caption: string;

  /** The channels value. */
  channels: ChannelType[];

  /** The mediaIds value. */
  mediaIds: string[];

  /** The revision value. */
  revision: number;

  /** The persisted recipe, absent on older drafts. */
  composition?: DraftCompositionModel | null;

  /** The approvedRevision value. */
  approvedRevision: number | null;

  /** The status value. */
  status: DraftStatus;

  /** The createdAt value. */
  createdAt: string;

  /** The updatedAt value. */
  updatedAt: string;

  /** When the post was archived; absent from an open one. */
  archivedAt?: string | null;

  /** The channel limits the post breaks; only a save or a single read answers them. */
  limitBreaches?: ChannelBreachModel[];
}
