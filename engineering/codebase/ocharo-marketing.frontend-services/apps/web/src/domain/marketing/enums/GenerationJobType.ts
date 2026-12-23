/** Defines how an image is made. */
export const GenerationJobType = {
  /** Refers to a card drawn from a post’s composition. */
  Card: 'card',
  /** Refers to an image a provider generates from a prompt. */
  Image: 'image',
} as const;

export type GenerationJobType = (typeof GenerationJobType)[keyof typeof GenerationJobType];
