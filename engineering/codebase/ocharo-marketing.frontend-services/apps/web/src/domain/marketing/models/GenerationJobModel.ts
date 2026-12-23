import type { GenerationJobStatus } from '../enums/GenerationJobStatus';
import type { GenerationJobType } from '../enums/GenerationJobType';

/** Represents one request for an image or a card. */
export interface GenerationJobModel {
  /** The id value. */
  id: string;

  /** The kind value. */
  kind: GenerationJobType;

  /** The provider value. */
  provider: string;

  /** The prompt value. */
  prompt: string;

  /** The productId value. */
  productId: string | null;

  /** The status value. */
  status: GenerationJobStatus;

  /** The createdAt value. */
  createdAt: string;

  /** The outputAssetIds value. */
  outputAssetIds: string[];

  /** Why the job failed, or what it waits for. */
  message: string | null;

  /** The images the job works from; empty for a card. */
  referenceAssetIds?: string[];

  /** The model asked for; `null` when the provider chooses. */
  model?: string | null;
}
