import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import type { Result } from '@wod-sdk-beta/fe/foundation/results';

import type { DraftModel } from '../../domain/marketing';
import { postsApi } from '../../integration/posts';
import { useMarketingWorkspace } from '../common';

/** @internal The status of a post that is gone. */
const NotFoundStatus = 404;

/** Manages the acts on a stored post beside its editing; `onGone` hears of a post somebody else deleted. */
export function usePostActions(onGone: (id: string) => void = () => {}) {
  const desk = useMarketingWorkspace();

  /** Runs one act on a stored post, and reports the post gone when the API holds it no more. */
  async function act<T>(label: string, id: string, operation: () => Promise<Result<T, ApiFailure>>) {
    const result = await desk.execute(label, operation);
    if (!result.ok && result.failure.status === NotFoundStatus) onGone(id);
    return result;
  }

  /** Archives a post; resolves the archived version, `null` when refused. */
  async function archive(id: string): Promise<DraftModel | null> {
    const result = await act('archive', id, () => postsApi.archiveDraft(id));
    if (!result.ok) return null;
    desk.notice.value = 'Post archived. Find it under Archived.';
    return result.value;
  }

  /** Restores an archived post; resolves the open version, `null` when refused. */
  async function restore(id: string): Promise<DraftModel | null> {
    const result = await act('restore', id, () => postsApi.restoreDraft(id));
    if (!result.ok) return null;
    desk.notice.value = 'Post restored.';
    return result.value;
  }

  /** Deletes a post with its earlier revisions; resolves whether it is gone. */
  async function remove(id: string): Promise<boolean> {
    const result = await act('delete', id, () => postsApi.deleteDraft(id));
    if (!result.ok) return false;
    desk.notice.value = 'Post deleted.';
    return true;
  }

  /** Copies the stored revision of a post and opens the copy; resolves whether the API found no post. */
  async function duplicate(id: string): Promise<boolean> {
    const result = await desk.execute(
      'duplicate',
      () => desk.once(`duplicate ${id}`, null, (operationId) => postsApi.duplicateDraft(id, operationId)),
      { isRepeatable: true },
    );
    if (!result.ok) return result.failure.status === NotFoundStatus;
    desk.navigate(`/posts/${result.value.id}`);
    desk.notice.value = 'This is the copy. The original post is unchanged.';
    return false;
  }

  return { archive, restore, remove, duplicate };
}
