import { computed, ref } from 'vue';

import type { PostEditModel } from '../../domain/marketing';
import { useMarketingWorkspace } from '../common';
import { PostEditExtensions } from './PostEditExtensions';

/** Represents the card render an editor waits for. */
export interface CardRenderState {
  readonly jobId: string;
  /** The recipe the card was rendered from. */
  readonly signature: string;
}

/** Manages the rendering of a post's card; a finished one fits only the recipe it was rendered from. */
export function useCardRender(form: PostEditModel, initial: CardRenderState | null = null) {
  const desk = useMarketingWorkspace();
  const state = ref<CardRenderState | null>(initial);
  const composition = computed(() => PostEditExtensions.toComposition(form));
  const signature = computed(() => JSON.stringify(composition.value));
  const job = computed(() => desk.workspace.value?.generationJobs.find((item) => item.id === state.value?.jobId));
  /** Whether the finished card still shows what the recipe says. */
  const canUse = computed(
    () =>
      job.value?.status === 'completed' &&
      state.value?.signature === signature.value &&
      job.value.outputAssetIds.length > 0,
  );

  /** Queues the card of the current recipe. */
  async function render(): Promise<void> {
    const rendered = signature.value;
    const result = await desk.renderCard({ ...composition.value });
    if (!result.ok) return;
    state.value = { jobId: result.value.id, signature: rendered };
  }

  /** Puts the finished card into the post in place of its images. */
  function use(): void {
    if (!job.value || !canUse.value) return;
    form.mediaIds = [...job.value.outputAssetIds];
    form.boundMediaIds = [...job.value.outputAssetIds];
    desk.notice.value = 'Prepared image added to the post.';
  }

  return { state, composition, signature, job, canUse, render, use };
}

/** The handle `useCardRender` returns. */
export type CardRender = ReturnType<typeof useCardRender>;
