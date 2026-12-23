import { onScopeDispose, ref, shallowRef } from 'vue';

import type { DraftModel } from '../../domain/marketing';
import { postsApi } from '../../integration/posts';
import { useMarketingWorkspace } from '../common';

/** Defines what an address of a post opens. */
export const StoredPostState = {
  Loading: 'loading',
  Ready: 'ready',
  /** Refers to an address no post answers. */
  Missing: 'missing',
  /** Refers to a post that could not be read now. */
  Unavailable: 'unavailable',
} as const;

export type StoredPostState = (typeof StoredPostState)[keyof typeof StoredPostState];

/** Manages the post an address names: the workspace's copy, or the API's for one the workspace does not list. */
export function useStoredPost(id: string | undefined) {
  const desk = useMarketingWorkspace();
  const post = shallowRef<DraftModel | null>(desk.workspace.value?.drafts.find((item) => item.id === id) ?? null);
  const state = ref<StoredPostState>(id && !post.value ? StoredPostState.Loading : StoredPostState.Ready);
  const controller = new AbortController();
  onScopeDispose(() => controller.abort());

  /** Reads the post. */
  async function load(): Promise<void> {
    if (!id) return;
    state.value = StoredPostState.Loading;
    const result = await postsApi.getDraft(id, controller.signal);
    if (controller.signal.aborted) return;
    if (result.ok) {
      post.value = result.value;
      state.value = StoredPostState.Ready;
      return;
    }
    if (result.failure.status === 404) {
      state.value = StoredPostState.Missing;
      return;
    }
    state.value = StoredPostState.Unavailable;
    desk.error.value = desk.failureMessage(result.failure) || null;
  }

  if (state.value === StoredPostState.Loading) void load();
  return { post, state, load };
}
