import type { ChannelType } from '../enums/ChannelType';
import type { LocaleType } from '../enums/LocaleType';

/** Represents what an operator edits in a post: its text, its channels, its images and the recipe of its card. */
export interface PostEditModel {
  title: string;
  /** The card's second line. */
  subtitle: string;
  productId: string;
  presetId: string;
  /** The matching fabric photo, `''` for none. */
  fabricAssetId: string;
  /** The placement on the card; `null` while its field is empty. */
  scale: number | null;
  offsetX: number | null;
  offsetY: number | null;
  mediaIds: string[];
  /** The chosen images rendered from this recipe; a change of the recipe drops them. */
  boundMediaIds: string[];
  locale: LocaleType;
  caption: string;
  channels: ChannelType[];
}
