/** Defines the kind of channel limit a post breaks. */
export const ChannelLimitType = {
  /** Refers to a text over the channel's length. */
  TextLength: 'text-length',
  /** Refers to a post without the text the channel needs. */
  TextMissing: 'text-missing',
  /** Refers to a post without the image the channel needs. */
  ImageMissing: 'image-missing',
  /** Refers to more images than the channel takes in one post. */
  ImageCount: 'image-count',
  /** Refers to an image in a format the channel does not take. */
  ImageFormat: 'image-format',
  /** Refers to an image over the channel's upload size. */
  ImageSize: 'image-size',
} as const;

export type ChannelLimitType = (typeof ChannelLimitType)[keyof typeof ChannelLimitType];
