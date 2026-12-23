import { shallowRef } from 'vue';

import { LocaleType, MarketingExtensions } from '../../domain/marketing';
import { useMarketingWorkspace } from '../common';
import type { PostEditor } from './UsePostEditor';

/** @internal What the operator reads when an answer came for a product or language no longer chosen. */
const StaleAnswer = 'The product or language changed meanwhile, so the prepared text was left out.';

/** Manages the prepared captions of a post; nothing replaces the text without the operator's click. */
export function useCaptionHelp({ form, product, replaceCaption }: PostEditor) {
  const desk = useMarketingWorkspace();
  /** The text a provider suggested, `null` while none waits. */
  const suggestion = shallowRef<string | null>(null);

  /** Asks for a text on the chosen product and language; `null` when it was refused or they changed meanwhile. */
  async function ask<T extends { readonly ok: boolean }>(request: () => Promise<T>): Promise<T | null> {
    const subject = `${form.productId} ${form.locale}`;
    const result = await request();
    if (subject === `${form.productId} ${form.locale}`) return result;
    if (result.ok) desk.notice.value = StaleAnswer;
    return null;
  }

  /** Puts the saved template on screen, filled with the product's facts. */
  async function useFacts(): Promise<void> {
    const chosen = product.value;
    if (!chosen) return;
    const result = await ask(() => desk.renderCaption(chosen.id, form.locale));
    if (!result) return;
    if (result.ok) {
      replaceCaption(result.value.caption);
      return;
    }
    // Only the Uzbek facts can be written without the template.
    if (form.locale !== LocaleType.Uzbek) return;
    replaceCaption(MarketingExtensions.buildCaption(chosen));
    desk.notice.value = 'The template did not answer. The text holds only the basic Uzbek facts; check it.';
  }

  /** Asks the text provider for a suggestion beside the current caption. */
  async function suggest(): Promise<void> {
    const facts = product.value ? MarketingExtensions.buildCaption(product.value) : '';
    const result = await ask(() => desk.assist(`${facts}\n\n${form.caption}`, 'caption', form.locale));
    if (result?.ok) suggestion.value = result.value.text;
  }

  /** Replaces the caption with the suggestion. */
  function applySuggestion(): void {
    if (suggestion.value === null) return;
    replaceCaption(suggestion.value);
    suggestion.value = null;
  }

  return { suggestion, useFacts, suggest, applySuggestion };
}
