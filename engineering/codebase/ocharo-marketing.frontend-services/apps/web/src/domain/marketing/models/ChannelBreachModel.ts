import type { ChannelType } from '../enums/ChannelType';

/** Represents one channel limit a post breaks, in the channel's own count. */
export interface ChannelBreachModel {
  channel: ChannelType;
  limit: string;
  maximum: number | null;
  actual: number | null;
  /** The image that breaks the limit, `null` for a limit of the whole post. */
  assetId: string | null;
  /** The API's explanation. */
  message: string;
}
