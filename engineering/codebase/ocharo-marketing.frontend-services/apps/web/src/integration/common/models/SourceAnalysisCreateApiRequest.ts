import type { LocaleType } from '../../../domain/marketing';

/** Requests one idempotent, explicit source-image analysis. */
export interface SourceAnalysisCreateApiRequest {
  operationId: string;
  assetIds: string[];
  provider: 'openai';
  locale: LocaleType;
  prompt?: string;
}
