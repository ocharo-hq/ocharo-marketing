import { computed, onScopeDispose, ref, shallowReactive, shallowRef, watch, type MaybeRefOrGetter } from 'vue';
import { deepEqual } from '@wod-sdk-beta/fe/foundation/collections';
import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import {
  DefaultPageSizes,
  LoadMoreState,
  useLoadMore,
  type LoadMoreSource,
} from '@wod-sdk-beta/fe/foundation/virtualization';

import type { InquiryModel, InquiryPageModel } from '../../domain/marketing';
import { inquiriesApi, type InquirySearchApiRequest } from '../../integration/inquiries';
import { useMarketingWorkspace } from '../common';
import { createInquiryEdit, type InquiryEdit } from './InquiryEdit';
import { InquiryExtensions } from './InquiryExtensions';
import { announceInquirySave } from './UseNewInquiryCount';
import { useTabReturn } from './UseTabReturn';

/** Defines what the list is narrowed to; an absent filter keeps every enquiry. */
export type InquiryFilters = Omit<InquirySearchApiRequest, 'offset' | 'limit'>;

/** @internal Represents what a page read tells besides its enquiries. */
interface InquiryListMeta {
  readonly observedAt: string;
}

/** @internal How many new enquiries a repeated read still tells apart from ones that left the list. */
const ArrivalMargin = 20;
/** @internal The height of a card before it is measured (px). */
const EstimatedCardHeight = 640;

/** Manages the enquiry list and the edits on it; edits outlive every read of the list. */
export function useInquiries(list: MaybeRefOrGetter<HTMLElement | null>) {
  const desk = useMarketingWorkspace();
  const filters = shallowRef<InquiryFilters>({});
  const isRefreshing = ref(false);
  const edits = shallowReactive(new Map<string, InquiryEdit>());
  const shownCount = shallowRef(0);
  let isDisposed = false;
  onScopeDispose(() => (isDisposed = true));
  /** Whether the next read repeats the list's start. */
  let isRepeating = false;
  /** The repeated start, until the list is reconciled with it. */
  let start: { readonly page: InquiryPageModel; readonly limit: number } | null = null;
  /** How many listed enquiries the server's list no longer holds. */
  let surplus = 0;

  function report(failure: ApiFailure): void {
    desk.error.value = desk.failureMessage(failure) || null;
  }

  const source: LoadMoreSource<InquiryModel, number, InquiryListMeta, ApiFailure> = {
    async read({ cursor, limit: size, signal }) {
      const isStart = isRepeating;
      const limit = isStart ? Math.min(size + ArrivalMargin, DefaultPageSizes.maximum) : size;
      const read = (offset: number) => inquiriesApi.searchInquiries({ ...filters.value, offset, limit }, signal);
      const known = loader.total.value ?? 0;
      const offset = Math.max(0, (cursor ?? 0) - surplus);
      let result = await read(offset);
      // Enquiries that left the list since the last read moved the later ones up.
      const left = result.ok && offset > 0 ? known - result.value.total : 0;
      if (left > 0) result = await read(Math.max(0, offset - left));
      if (!result.ok) {
        if (!signal.aborted) report(result.failure);
        return result;
      }
      const page = result.value;
      if (isStart) start = { page, limit };
      else surplus = 0;
      const next = page.offset + page.items.length;
      return ResultExtensions.ok({
        items: page.items,
        next: page.items.length === 0 || next >= page.total ? null : next,
        total: page.total,
        meta: { observedAt: page.observedAt },
      });
    },
    shift: (cursor, delta) => (cursor === null ? null : Math.max(0, cursor + delta)),
  };
  const loader = useLoadMore<InquiryModel, number, InquiryListMeta>({
    source,
    key: (inquiry) => inquiry.id,
    list,
    query: filters,
    isWindowed: false,
    estimatedRowHeight: EstimatedCardHeight,
    firstPageSize: () => Math.min(Math.max(DefaultPageSizes.minimum, shownCount.value), DefaultPageSizes.maximum),
    isSameItem: (current, next) => current.revision === next.revision,
    refreshesOnFocus: false,
  });
  /** The listed enquiries, in the server's order. */
  const listed = computed(() => loader.items.value.flatMap(({ id }) => edits.get(id) ?? []));
  /** The enquiries with open edits that the list no longer shows. */
  const held = computed(() => {
    const ids = new Set(loader.items.value.map(({ id }) => id));
    return [...edits.values()].filter((edit) => edit.isOpen && !ids.has(edit.id));
  });
  const openCount = computed(() => [...edits.values()].filter((edit) => edit.isOpen).length);

  // Runs before any render, so every listed enquiry has its edits and a closed one leaves nothing behind.
  watch(
    loader.items,
    (inquiries) => {
      shownCount.value = inquiries.length;
      const ids = new Set(inquiries.map(({ id }) => id));
      for (const inquiry of inquiries) {
        const edit = edits.get(inquiry.id);
        if (edit) edit.receive(inquiry);
        else edits.set(inquiry.id, createInquiryEdit(inquiry, report));
      }
      for (const [id, edit] of edits) if (!ids.has(id) && !edit.isOpen) edits.delete(id);
    },
    { flush: 'sync' },
  );
  useTabReturn(() => void catchUp());

  /** Drops the enquiries that left the list; one with open edits stays in its place until they are settled. */
  function reconcile(): void {
    if (!start || loader.state.value === LoadMoreState.FirstLoad) return;
    const { page, limit } = start;
    start = null;
    const ids = new Set(page.items.map(({ id }) => id));
    const absent = loader.items.value.filter(({ id }) => !ids.has(id));
    // Past the margin an absent enquiry may only have been pushed down by newer ones.
    const isProven = page.items.length === page.total || ids.size + absent.length <= limit;
    const isOpen = ({ id }: InquiryModel) => edits.get(id)?.isOpen === true;
    const gone = isProven ? absent.filter((inquiry) => !isOpen(inquiry)) : [];
    for (const { id } of absent.filter(isOpen)) void edits.get(id)?.recheck();
    for (const { id } of gone) loader.remove(id);
    surplus = absent.length - gone.length;
    if (gone.length > 0 && loader.items.value.length === 0) loader.reset();
  }

  /** Reads the list's start again without moving the reader: new enquiries come in, answered ones leave. */
  async function catchUp(): Promise<void> {
    isRepeating = true;
    const read = loader.refreshHead();
    isRepeating = false;
    await read;
    reconcile();
  }

  /** Reads the whole list again, as many enquiries as it shows. */
  async function refresh(): Promise<void> {
    if (isRefreshing.value) return;
    isRefreshing.value = true;
    await loader.refresh();
    isRefreshing.value = false;
  }

  /** Narrows the list; the same filters read it again. */
  function narrow(next: InquiryFilters): void {
    if (deepEqual(next, filters.value)) void refresh();
    else filters.value = next;
  }

  /** @internal Runs one enquiry's save, reports it and brings the list up to date. */
  async function settle(edit: InquiryEdit, send: () => Promise<boolean>): Promise<void> {
    desk.notice.value = null;
    if (!(await send())) return;
    desk.notice.value = 'Follow-up saved. No outgoing message or order was created.';
    announceInquirySave();
    if (isDisposed) return;
    const isListed = loader.items.value.some(({ id }) => id === edit.id);
    const observedAt = loader.meta.value?.observedAt ?? new Date().toISOString();
    if (isListed && InquiryExtensions.fits(edit.stored, filters.value, observedAt)) loader.upsert(edit.stored);
    else if (isListed && !edit.isOpen) loader.remove(edit.id);
    else if (!isListed && !edit.isOpen) edits.delete(edit.id);
    await catchUp();
  }

  return {
    loader,
    listed,
    held,
    openCount,
    isRefreshing,
    refresh,
    narrow,
    save: (edit: InquiryEdit) => settle(edit, edit.submit),
    /** Saves the edits over the version someone else saved. */
    keepMine: (edit: InquiryEdit) => settle(edit, edit.keepMine),
  };
}
