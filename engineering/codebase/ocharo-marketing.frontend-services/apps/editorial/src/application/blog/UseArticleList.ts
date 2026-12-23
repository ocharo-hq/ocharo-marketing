import { computed, onScopeDispose, reactive, shallowRef, watch } from 'vue';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import {
  LoadMoreState,
  offsetPaging,
  useLoadMore,
  type UseLoadMoreOptions,
} from '@wod-sdk-beta/fe/foundation/virtualization';
import { useRefresh } from '@wod-sdk-beta/fe/query';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import type { ArticleSummary } from '../../domain/blog/BlogModels';
import { blogApi } from '../../integration/blog';
import { useBlogStore } from './BlogStore';

/** Manages the story list for the current filters, a page at a time; `list` is the element holding the rows. */
export function useArticleList(list: UseLoadMoreOptions<ArticleSummary, number, undefined, never>['list']) {
  const store = useBlogStore();
  const filter = reactive({ status: '', topic: '', q: '', language: '', publication: '' });
  /** The filters the list shows; typing settles before they follow. */
  const applied = shallowRef({ ...filter });
  let debounce: ReturnType<typeof setTimeout> | undefined;
  /** Every story of the last read: the API answers the whole list, so a later page needs no request. */
  let all: ArticleSummary[] = [];

  const loader = useLoadMore({
    source: offsetPaging<ArticleSummary>(async ({ offset, limit, signal }) => {
      if (offset === 0) {
        const query = Object.fromEntries(Object.entries(applied.value).filter(([, value]) => value !== ''));
        const result = await blogApi.list(query, signal);
        if (!result.ok) return result;
        all = result.value;
      }
      return ResultExtensions.ok({ items: all.slice(offset, offset + limit), total: all.length });
    }),
    key: (story) => story.id,
    list,
    query: applied,
    // A table body takes no padding, which the window would need above and below its rows.
    isWindowed: false,
    onFailure: (failure) => store.fail(requestFailureMessage(failure)),
  });

  watch(
    () => ({ ...filter }),
    (next) => {
      clearTimeout(debounce);
      debounce = setTimeout(() => (applied.value = next), 180);
    },
  );
  onScopeDispose(() => clearTimeout(debounce));

  const { refresh, refreshing } = useRefresh(loader.refresh);
  return {
    filter,
    loader,
    articles: loader.items,
    total: computed(() => loader.total.value ?? loader.items.value.length),
    isFirstLoad: computed(() => loader.state.value === LoadMoreState.FirstLoad),
    isUnavailable: computed(() => loader.state.value === LoadMoreState.Unavailable),
    refresh,
    refreshing,
    /** Reads the list again without the refresh placeholders. */
    reload: loader.refresh,
  };
}
