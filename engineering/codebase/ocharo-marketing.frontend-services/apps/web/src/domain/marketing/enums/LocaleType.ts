/** Defines the languages a post is written in. */
export const LocaleType = {
  /** Refers to Uzbek in Latin script. */
  Uzbek: 'uz',
  /** Refers to Russian. */
  Russian: 'ru',
  /** Refers to English. */
  English: 'en',
} as const;

export type LocaleType = (typeof LocaleType)[keyof typeof LocaleType];

/** Maps each post language to its name. */
export const LocaleTypeLabels: Readonly<Record<LocaleType, string>> = {
  [LocaleType.Uzbek]: 'Uzbek',
  [LocaleType.Russian]: 'Russian',
  [LocaleType.English]: 'English',
};
