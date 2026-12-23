/** Defines where Ocharo reaches its audience. */
export const ChannelType = {
  /** Refers to the Instagram account. */
  Instagram: 'instagram',
  /** Refers to the Telegram channel. */
  Telegram: 'telegram',
  /** Refers to the X account. */
  X: 'x',
  /** Refers to customer messaging on WhatsApp. */
  Whatsapp: 'whatsapp',
  /** Refers to the Ocharo Blog. */
  Blog: 'blog',
  /** Refers to the Atlas app. */
  Atlas: 'atlas',
  /** Refers to the Wear app. */
  Wear: 'wear',
  /** Refers to the web catalogue. */
  Catalogue: 'catalogue',
} as const;

export type ChannelType = (typeof ChannelType)[keyof typeof ChannelType];

/** Maps each channel to its name. */
export const ChannelTypeLabels: Readonly<Record<ChannelType, string>> = {
  [ChannelType.Instagram]: 'Instagram',
  [ChannelType.Telegram]: 'Telegram',
  [ChannelType.X]: 'X',
  [ChannelType.Whatsapp]: 'WhatsApp',
  [ChannelType.Blog]: 'Ocharo Blog',
  [ChannelType.Atlas]: 'Atlas',
  [ChannelType.Wear]: 'Wear',
  [ChannelType.Catalogue]: 'Catalogue',
};

/** The channels a draft can target, in the order people see them. */
export const PostingChannels = [
  ChannelType.Instagram,
  ChannelType.Telegram,
  ChannelType.X,
  ChannelType.Whatsapp,
] as const;

/** The channels a recurring posting slot can fill. */
export const SlotChannels = [ChannelType.Telegram, ChannelType.Instagram, ChannelType.X] as const;
