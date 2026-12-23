import { ref, shallowRef } from 'vue';

import type { BlogStoryModel } from '../../domain/marketing';
import { useMarketingWorkspace } from '../common';

/** Manages the published Blog stories a post can announce. */
export function useBlogStories() {
  const desk = useMarketingWorkspace();
  /** The stories, `null` until the first good read. */
  const stories = shallowRef<BlogStoryModel[] | null>(null);
  const isLoading = ref(false);
  /** Why the last read failed, `null` while it is fine. */
  const failure = ref<string | null>(null);

  /** Reads the stories; the last good list stays when a later read fails. */
  async function load(): Promise<void> {
    if (isLoading.value) return;
    isLoading.value = true;
    failure.value = null;
    const result = await desk.getBlogStories();
    isLoading.value = false;
    failure.value = result.ok ? null : desk.failureMessage(result.failure);
    if (result.ok) stories.value = result.value;
    else if (failure.value) desk.error.value = failure.value;
  }

  return { stories, isLoading, failure, load };
}
