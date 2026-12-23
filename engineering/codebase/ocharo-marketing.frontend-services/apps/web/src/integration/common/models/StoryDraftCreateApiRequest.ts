import type { ChannelType, LocaleType } from '../../../domain/marketing';

/** Defines the draft that announces one Blog story. */
export interface StoryDraftCreateApiRequest {
  /** The story's public address. */
  readonly link: string;
  /** The product whose image the draft carries. */
  readonly productId: string;
  readonly channels: readonly ChannelType[];
  readonly locale: LocaleType;
  readonly presetId: string;
}
