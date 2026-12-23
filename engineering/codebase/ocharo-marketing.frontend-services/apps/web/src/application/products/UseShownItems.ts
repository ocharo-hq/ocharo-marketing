import { computed, shallowRef, watch, type MaybeRefOrGetter } from 'vue';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import { DefaultPageSizes, LoadMoreState, offsetPaging, useLoadMore } from '@wod-sdk-beta/fe/foundation/virtualization';

/** Defines a list already in memory that renders a page at a time. */
export interface ShownItemsOptions<TItem> {
  /** The whole list, as it stands now. */
  readonly items: () => readonly TItem[];
  readonly key: (item: TItem) => string;
  /** The element whose direct children are the rendered items. */
  readonly list: MaybeRefOrGetter<HTMLElement | null>;
  /** A change starts over from the first page. */
  readonly query?: () => unknown;
}

/** Manages how much of an in-memory list renders: a first page, `Show more`, then more as the reader scrolls. */
export function useShownItems<TItem>(options: ShownItemsOptions<TItem>) {
  /** How many to keep on screen while the list is read again. */
  const kept = shallowRef(0);
  const loader = useLoadMore({
    source: offsetPaging<TItem>(async ({ offset, limit }) => {
      const all = options.items();
      return ResultExtensions.ok({ items: all.slice(offset, offset + limit), total: all.length });
    }),
    key: options.key,
    list: options.list,
    query: options.query,
    isWindowed: false,
    refreshesOnFocus: false,
    firstPageSize: () => Math.max(DefaultPageSizes.minimum, kept.value),
  });
  const size = computed(() => {
    const loaded = loader.items.value.length;
    return loader.state.value === LoadMoreState.End ? Math.max(loaded, DefaultPageSizes.minimum) : loaded;
  });
  /** The rendered slice, always of the list's current records. */
  const shown = computed(() => options.items().slice(0, size.value));

  // A list that grew past its loaded end is read again, so `Show more` comes back.
  watch(
    () => loader.state.value === LoadMoreState.End && options.items().length > size.value,
    async (isCut) => {
      if (!isCut) return;
      kept.value = size.value;
      const read = loader.refresh();
      kept.value = 0;
      await read;
    },
  );

  return { loader, shown };
}
