import type { ChannelType, LocaleType } from '../../../domain/marketing';

/** Defines one draft per named product, all on the same card, channels and text. */
export interface BulkDraftCreateApiRequest {
  readonly productIds: readonly string[];
  readonly locale: LocaleType;
  readonly presetId: string;
  readonly channels: readonly ChannelType[];
  /** The caption template; `null` follows the saved one. */
  readonly template: string | null;
}
