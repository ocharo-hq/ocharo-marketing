import { computed, onScopeDispose, shallowRef } from 'vue';

import type { CardRendererModel } from '../../domain/marketing';
import { postsApi } from '../../integration/posts';

/** Manages whether the server can render cards; an unanswered question leaves the acts to the API. */
export function useCardRenderer() {
  const status = shallowRef<CardRendererModel | null>(null);
  const controller = new AbortController();
  /** Why no card can be rendered now, `null` when one can or nobody knows. */
  const reason = computed(() =>
    status.value?.isAvailable === false ? (status.value.message ?? 'Cards cannot be rendered now.') : null,
  );
  onScopeDispose(() => controller.abort());

  /** Asks the server again. */
  async function check(): Promise<void> {
    const result = await postsApi.getCardRenderer(controller.signal);
    if (result.ok) status.value = result.value;
  }

  void check();
  return { reason, check };
}
