import type { ChannelType, DraftCompositionModel, LocaleType } from '../../../domain/marketing';

/** Defines the DraftCreateUpdateApiRequest wire payload. */
export interface DraftCreateUpdateApiRequest {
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

  /** The expectedRevision value. */
  expectedRevision?: number;

  /** The reviewed card recipe retained for subsequent edits. */
  composition?: DraftCompositionModel | null;
}
