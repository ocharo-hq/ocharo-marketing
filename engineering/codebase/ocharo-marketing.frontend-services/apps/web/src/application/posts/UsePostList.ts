import { shallowRef, watch, type MaybeRefOrGetter } from 'vue';
import { useDebouncedValue } from '@wod-sdk-beta/fe/foundation/async';
import { useLoadMore } from '@wod-sdk-beta/fe/foundation/virtualization';

import type { DraftModel } from '../../domain/marketing';
import { postsApi } from '../../integration/posts';
import { numberedPaging, useMarketingWorkspace } from '../common';
import { usePostActions } from './UsePostActions';

/** @internal How long typing settles before the posts are searched (ms). */
const SearchDelayMs = 250;

/** Defines which posts the list shows. */
export const PostFilterType = {
  /** Refers to every open post. */
  All: 'all',
  /** Refers to the open posts nobody reviewed since their last change. */
  Draft: 'draft',
  /** Refers to the open posts whose current text was reviewed. */
  Approved: 'approved',
  /** Refers to the posts taken off the list. */
  Archived: 'archived',
} as const;

export type PostFilterType = (typeof PostFilterType)[keyof typeof PostFilterType];

/** @internal The review statuses the API filters by. */
const StatusFilters: readonly string[] = [PostFilterType.Draft, PostFilterType.Approved];

/** Reads a filter from an address, every open post by default. */
export function readPostFilter(value: unknown): PostFilterType {
  return Object.values(PostFilterType).find((item) => item === value) ?? PostFilterType.All;
}

/** Manages the saved posts page by page, with their filter, search and acts. */
export function usePostList(list: MaybeRefOrGetter<HTMLElement | null>, initialFilter: PostFilterType) {
  const desk = useMarketingWorkspace();
  // A post somebody else deleted leaves the list, without moving the reader.
  const actions = usePostActions((id) => loader.remove(id));
  const filter = shallowRef<PostFilterType>(initialFilter);
  const search = shallowRef('');
  const searchText = useDebouncedValue(() => search.value.trim(), SearchDelayMs);
  const loader = useLoadMore<DraftModel, number>({
    source: numberedPaging((page, signal) =>
      postsApi.getDraftPage(
        {
          ...page,
          status: StatusFilters.includes(filter.value) ? filter.value : undefined,
          isArchived: filter.value === PostFilterType.Archived,
          searchText: searchText.value || undefined,
        },
        signal,
      ),
    ),
    key: (post) => post.id,
    list,
    query: () => [filter.value, searchText.value],
    layout: 'grid',
    isWindowed: false,
    onFailure: (failure) => (desk.error.value = desk.failureMessage(failure) || null),
  });

  // The frame's Refresh reads the workspace alone; the list follows it.
  watch(desk.loading, (isLoading) => {
    if (isLoading && desk.busy.value === null) void loader.refresh();
  });

  /** Copies a post and opens the copy; the post or its copy may be gone, so the list is then read again. */
  async function duplicate(id: string): Promise<void> {
    if (await actions.duplicate(id)) await loader.refresh();
  }

  /** Archives a post, which leaves this list. */
  async function archive(post: DraftModel): Promise<void> {
    if (await actions.archive(post.id)) loader.remove(post.id);
  }

  /** Restores a post, which leaves the archive. */
  async function restore(post: DraftModel): Promise<void> {
    if (await actions.restore(post.id)) loader.remove(post.id);
  }

  /** Deletes a post for good. */
  async function remove(post: DraftModel): Promise<void> {
    if (await actions.remove(post.id)) loader.remove(post.id);
  }

  return { filter, search, searchText, loader, duplicate, archive, restore, remove };
}
