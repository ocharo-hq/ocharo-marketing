<script setup lang="ts">
import { computed, reactive, useTemplateRef } from 'vue';
import { Button, LoadMoreButton, NewItemsButton } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion, SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import { SearchInput } from '@wod-sdk-beta/fe/presentation/forms';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import { useOcharoApps } from '@ocharomarketing/connect/OcharoAppsConfig';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../application/common';
import { useInquiries, type InquiryEdit } from '../../application/inquiries';
import {
  InquiryFollowUpStatus,
  InquiryFollowUpStatusLabels,
  InquiryStatus,
  InquiryStatusLabels,
} from '../../domain/marketing';
import InquiryCard from './components/InquiryCard.vue';

/** @internal The key of the public site every enquiry comes from. */
const PublicSiteKey = 'blog';

/** Renders the enquiries visitors sent and the follow-up each one gets. */
defineOptions({ name: 'InquiriesPage' });
const { t, formatWhen, formatNumber } = useUiLocale();
const desk = useMarketingWorkspace();
const siteUrl = useOcharoApps().find((app) => app.key === PublicSiteKey)?.url;
const list = useTemplateRef<HTMLElement>('list');
const { loader, listed, held, openCount, isRefreshing, refresh, narrow, save, keepMine } = useInquiries(list);
/** The filters as typed; `''` keeps every enquiry. */
const typed = reactive<{ search: string; status: InquiryStatus | ''; followUp: InquiryFollowUpStatus | '' }>({
  search: '',
  status: '',
  followUp: '',
});
const statusOptions = computed(() => [
  { value: '' as const, label: t('All statuses') },
  ...Object.values(InquiryStatus).map((status) => ({ value: status, label: t(InquiryStatusLabels[status]) })),
]);
const followUpOptions = computed(() => [
  { value: '' as const, label: t('All follow-ups') },
  ...Object.values(InquiryFollowUpStatus).map((status) => ({
    value: status,
    label: t(InquiryFollowUpStatusLabels[status]),
  })),
]);
const pieceNames = computed(() => new Map(desk.workspace.value?.products.map(({ id, name }) => [id, name])));

/** Reads the list the filters describe. */
function applyFilters(): void {
  const search = typed.search.trim();
  narrow({
    ...(search ? { search } : {}),
    ...(typed.status ? { status: typed.status } : {}),
    ...(typed.followUp ? { followUp: typed.followUp } : {}),
  });
}

/** Resolves what a card shows besides the enquiry itself. */
function surroundings({ stored }: InquiryEdit) {
  return {
    observedAt: loader.meta.value?.observedAt,
    pieceName: pieceNames.value.get(stored.productId ?? ''),
    siteUrl,
  };
}
</script>

<template>
  <section class="space-y-5">
    <header>
      <p class="text-xs uppercase tracking-widest text-primary">{{ t('Ocharo enquiries') }}</p>
      <h1 class="mt-2 font-editorial text-3xl">{{ t('Conversations to continue') }}</h1>
      <p class="mt-3 text-sm text-muted-foreground">
        {{ t('Assign the next conversation, record its outcome, and keep a follow-up date.') }}
      </p>
    </header>
    <form
      class="flex flex-wrap items-end gap-3 rounded-2xl border border-border bg-card p-4"
      @submit.prevent="applyFilters"
    >
      <label class="block w-full min-w-0 text-xs font-semibold lg:w-auto lg:flex-1"
        >{{ t('Search enquiries') }}
        <SearchInput
          v-model="typed.search"
          :maxlength="200"
          autocomplete="off"
          class="mt-2 min-h-11"
          :placeholder="t('Name, contact, piece, owner or note')"
        />
      </label>
      <label class="block min-w-0 flex-1 basis-36 text-xs font-semibold lg:flex-none"
        >{{ t('Status') }}
        <MarketingSelect
          v-model="typed.status"
          class="mt-2 min-h-11 w-full"
          :label="t('Enquiry status')"
          :options="statusOptions"
        />
      </label>
      <label class="block min-w-0 flex-1 basis-36 text-xs font-semibold lg:flex-none"
        >{{ t('Follow-up') }}
        <MarketingSelect
          v-model="typed.followUp"
          class="mt-2 min-h-11 w-full"
          :label="t('Follow-up filter')"
          :options="followUpOptions"
        />
      </label>
      <Button type="submit" class="min-h-11">{{ t('Apply filters') }}</Button>
      <Button type="button" variant="outline" class="min-h-11" :is-loading="isRefreshing" @click="refresh">{{
        t('Refresh')
      }}</Button>
    </form>
    <div class="flex flex-wrap items-center justify-between gap-x-6 gap-y-1 text-sm">
      <p v-if="loader.total.value !== undefined" aria-live="polite">
        {{ t('{count} matching enquiries', { count: formatNumber(loader.total.value) }) }}
      </p>
      <p v-if="openCount" class="text-warning">
        {{ t('With unsaved changes: {count}', { count: openCount }) }}
      </p>
      <p v-if="loader.meta.value" class="text-xs text-muted-foreground">
        {{ t('Due as of {date} · Tashkent time', { date: formatWhen(loader.meta.value.observedAt) }) }}
      </p>
      <p v-if="loader.isStale.value" class="w-full text-xs text-warning" role="status">
        {{ t('The list could not refresh, so it may be out of date.') }}
      </p>
    </div>
    <section v-if="held.length" class="space-y-4" aria-labelledby="held-heading">
      <h2 id="held-heading" class="text-sm font-semibold">{{ t('Unsaved, outside this list') }}</h2>
      <InquiryCard
        v-for="edit in held"
        :key="edit.id"
        :edit="edit"
        v-bind="surroundings(edit)"
        @save="save(edit)"
        @keep="keepMine(edit)"
      />
    </section>
    <NewItemsButton :loader="loader" :label="(count) => t('New enquiries: {count}', { count })" />
    <DataRegion
      v-bind="loader.region.value"
      class="query-region"
      :empty-title="t('No enquiries in this view.')"
      :unavailable-title="t('Enquiries are unavailable right now.')"
      :loading-label="t('Loading enquiries…')"
      @retry="refresh"
    >
      <template #retry="{ retry }">
        <Button variant="outline" class="min-h-11" @click="retry">{{ t('Retry') }}</Button>
      </template>
      <template #skeleton>
        <div class="space-y-5" aria-hidden="true">
          <div v-for="card in 3" :key="card" class="space-y-4 rounded-2xl border border-border bg-card p-5 sm:p-6">
            <SkeletonState class="h-8 w-1/3" /><SkeletonState class="h-5 w-2/3" /><SkeletonState class="h-16 w-full" />
            <div class="grid gap-3 sm:grid-cols-2">
              <SkeletonState class="h-11 w-full" /><SkeletonState class="h-11 w-full" />
            </div>
            <SkeletonState class="h-24 w-full" />
          </div>
        </div>
      </template>
      <div ref="list" class="space-y-5" :aria-busy="isRefreshing || undefined">
        <InquiryCard
          v-for="(edit, index) in listed"
          :key="edit.id"
          :edit="edit"
          v-bind="{ ...surroundings(edit), ...loader.itemAttrs(index) }"
          @save="save(edit)"
          @keep="keepMine(edit)"
        />
      </div>
    </DataRegion>
    <LoadMoreButton :loader="loader" :label="t('Show more')" />
    <UnsavedChangesGuard :is-dirty="openCount > 0" />
  </section>
</template>
