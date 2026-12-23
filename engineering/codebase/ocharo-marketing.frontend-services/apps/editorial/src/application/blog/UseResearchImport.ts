import { ref, shallowRef } from 'vue';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import type { ResearchImport } from '../../domain/blog/BlogModels';
import { blogApi } from '../../integration/blog';
import { useBlogStore } from './BlogStore';

/** Manages the import of the research pack as drafts, one run at a time. */
export function useResearchImport() {
  const store = useBlogStore();
  const isImporting = ref(false);
  const imported = shallowRef<ResearchImport | null>(null);

  /** Imports the pack; tells whether the story list changed. */
  async function run(): Promise<boolean> {
    if (isImporting.value) return false;
    isImporting.value = true;
    const result = await blogApi.importResearch();
    isImporting.value = false;
    if (result.ok) imported.value = result.value;
    else store.fail(requestFailureMessage(result.failure));
    return result.ok;
  }

  return { isImporting, imported, run };
}
