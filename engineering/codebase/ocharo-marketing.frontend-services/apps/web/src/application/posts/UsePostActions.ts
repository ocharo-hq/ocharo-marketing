import type { DraftModel } from '../../domain/marketing';
import { postsApi } from '../../integration/posts';
import { useMarketingWorkspace } from '../common';

/** Manages the acts on a stored post beside its editing; a refusal says what still needs the post. */
export function usePostActions() {
  const desk = useMarketingWorkspace();

  /** Archives a post; resolves the archived version, `null` when refused. */
  async function archive(id: string): Promise<DraftModel | null> {
    const result = await desk.execute('archive', () => postsApi.archiveDraft(id));
    if (!result.ok) return null;
    desk.notice.value = 'Post archived. Find it under Archived.';
    return result.value;
  }

  /** Restores an archived post; resolves the open version, `null` when refused. */
  async function restore(id: string): Promise<DraftModel | null> {
    const result = await desk.execute('restore', () => postsApi.restoreDraft(id));
    if (!result.ok) return null;
    desk.notice.value = 'Post restored.';
    return result.value;
  }

  /** Deletes a post with its earlier revisions; resolves whether it is gone. */
  async function remove(id: string): Promise<boolean> {
    const result = await desk.execute('delete', () => postsApi.deleteDraft(id));
    if (!result.ok) return false;
    desk.notice.value = 'Post deleted.';
    return true;
  }

  /** Copies the stored revision of a post and opens the copy. */
  async function duplicate(id: string): Promise<void> {
    const result = await desk.execute(
      'duplicate',
      () => desk.once(`duplicate ${id}`, null, (operationId) => postsApi.duplicateDraft(id, operationId)),
      { isRepeatable: true },
    );
    if (!result.ok) return;
    desk.navigate(`/posts/${result.value.id}`);
    desk.notice.value = 'This is the copy. The original post is unchanged.';
  }

  return { archive, restore, remove, duplicate };
}
