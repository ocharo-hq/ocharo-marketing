import type { LocaleType } from '../../../domain/marketing';

/** Defines what the text provider is asked for; the call is paid. */
export interface TextSuggestionApiRequest {
  readonly prompt: string;
  /** The kind of text, such as `caption`. */
  readonly operation: string;
  readonly locale: LocaleType;
}
