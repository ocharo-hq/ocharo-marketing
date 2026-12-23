<script setup lang="ts">
import { useTemplateRef, type ComponentPublicInstance } from 'vue';
import { RouterLink } from 'vue-router';
import { Eye, ImageIcon, Search, ShoppingBag } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button, LoadMoreButton } from '@wod-sdk-beta/fe/presentation/actions';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeaderCell,
  TableRow,
} from '@wod-sdk-beta/fe/presentation/display';
import { SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useArticleList, useBlogStore, useResearchImport } from '../../application/blog';
import { languageLabels, publicationPath, statusLabels } from '../../domain/blog/BlogRules';
import StatusBadge from './components/StatusBadge.vue';

/** Every story with status, topic and search filters. */
defineOptions({ name: 'StoriesPage' });
const { t: ui, formatWhen } = useUiLocale();
const store = useBlogStore();
const body = useTemplateRef<ComponentPublicInstance>('body');
const list = useArticleList(body);
const { filter, articles, total, isFirstLoad, isUnavailable, refresh, refreshing } = list;
const { isImporting, imported, run: importResearch } = useResearchImport();

async function importDrafts() {
  if (await importResearch()) await list.reload();
}
</script>

<template>
  <section class="panel mb-6">
    <h2 class="font-editorial text-2xl">{{ ui('Editorial publications') }}</h2>
    <p class="my-3 text-sm">{{ ui('Atlas, Wear and Blog share reviewed revisions. Research enters as drafts.') }}</p>
    <div class="flex flex-wrap gap-3">
      <a class="btn-ghost" href="/preview/apps/atlas/" target="_blank">{{ ui('Preview Atlas ↗') }}</a
      ><a class="btn-ghost" href="/preview/apps/wear/" target="_blank">{{ ui('Preview Wear ↗') }}</a
      ><a class="btn-ghost" href="/catalogue/" target="_blank">{{ ui('Catalogue ↗') }}</a
      ><RightsButton needs="edit" :is-loading="isImporting" @click="importDrafts">{{
        ui('Import research drafts')
      }}</RightsButton>
    </div>
    <p role="status" class="mt-3 text-sm">
      <template v-if="imported">{{
        ui('Imported {created} drafts; preserved {skipped} existing items.', {
          created: imported.created.length,
          skipped: imported.skipped.length,
        })
      }}</template>
    </p>
  </section>
  <section>
    <h1 class="font-editorial text-4xl tracking-tight">{{ ui('Stories') }}</h1>
    <p class="mt-2 text-sm text-muted-foreground">
      <SkeletonState v-if="isFirstLoad" class="inline-block h-4 w-8" /><span v-else-if="!isUnavailable">{{
        total
      }}</span>
      {{ ui('stories. Published stories appear on the site, in RSS and the sitemap.') }}
    </p>
    <div class="panel mt-6 grid gap-3 p-4 md:grid-cols-[1fr_auto_auto] xl:grid-cols-[1fr_auto_auto_auto_auto]">
      <label class="relative">
        <span class="sr-only">{{ ui('Search') }}</span>
        <Icon :icon="Search" :size="16" class="absolute left-3 top-1/2 -translate-y-1/2 text-muted-foreground" />
        <input v-model="filter.q" class="field pl-9" :placeholder="ui('Title, URL or description')" />
      </label>
      <MarketingSelect
        v-model="filter.publication"
        class="md:w-48"
        :label="ui('Publication')"
        :options="[
          { value: '' as const, label: ui('All publications') },
          { value: 'atlas' as const, label: 'Atlas' },
          { value: 'wear' as const, label: 'Wear' },
          { value: 'blog' as const, label: ui('Blog') },
        ]"
      />
      <MarketingSelect
        v-model="filter.status"
        class="md:w-48"
        :label="ui('Status')"
        :options="[
          { value: '' as const, label: ui('All statuses') },
          ...Object.entries(statusLabels).map(([value, label]) => ({ value, label: ui(label) })),
        ]"
      />
      <MarketingSelect
        v-model="filter.topic"
        class="md:w-48"
        :label="ui('Topic')"
        :options="[
          { value: '' as const, label: ui('All topics') },
          ...store.topics.value.map((t) => ({ value: t.key, label: t.short })),
        ]"
      />
      <MarketingSelect
        v-model="filter.language"
        class="md:w-40"
        :label="ui('Language')"
        :options="[
          { value: '' as const, label: ui('All languages') },
          ...Object.entries(languageLabels).map(([value, label]) => ({ value, label: ui(label) })),
        ]"
      />
    </div>
    <div class="mt-4 flex justify-end">
      <Button variant="outline" :is-disabled="isFirstLoad || refreshing" :is-loading="refreshing" @click="refresh()">{{
        ui('Refresh')
      }}</Button>
    </div>
    <div class="query-region mt-4" :aria-busy="isFirstLoad || refreshing">
      <Table v-if="articles.length || isFirstLoad" is-hoverable radius="xl" container-class-name="bg-card">
        <TableHead>
          <TableRow>
            <TableHeaderCell>{{ ui('Story') }}</TableHeaderCell>
            <TableHeaderCell>{{ ui('Topic') }}</TableHeaderCell>
            <TableHeaderCell>{{ ui('Status') }}</TableHeaderCell>
            <TableHeaderCell>{{ ui('Published') }}</TableHeaderCell>
            <TableHeaderCell>{{ ui('Read') }}</TableHeaderCell>
            <TableHeaderCell
              ><span class="sr-only">{{ ui('View') }}</span></TableHeaderCell
            >
          </TableRow>
        </TableHead>
        <TableBody ref="body">
          <template v-if="isFirstLoad">
            <TableRow v-for="row in 5" :key="row" v-bind="{ 'aria-hidden': 'true' }">
              <TableCell v-for="cell in 6" :key="cell"><SkeletonState class="h-5 w-full" /></TableCell>
            </TableRow>
          </template>
          <TableRow v-for="(story, index) in articles" :key="story.id" v-bind="list.loader.itemAttrs(index)">
            <TableCell label="" class="max-w-md">
              <div class="min-w-0">
                <RouterLink
                  :to="`/stories/${story.id}`"
                  class="font-editorial text-base leading-tight hover:text-primary pointer-coarse:inline-flex pointer-coarse:min-h-11 pointer-coarse:items-center"
                  >{{ story.title }}</RouterLink
                >
                <p class="mt-1 truncate text-xs text-muted-foreground">
                  <span class="chip mr-1 bg-muted text-muted-foreground">{{ story.language.toUpperCase() }}</span
                  >{{ publicationPath(story) }}
                </p>
              </div>
            </TableCell>
            <TableCell>
              <SkeletonState v-if="refreshing" class="h-5 w-20" /><span v-else>{{ store.topicName(story.topic) }}</span>
            </TableCell>
            <TableCell>
              <SkeletonState v-if="refreshing" class="h-5 w-20" />
              <div v-else>
                <StatusBadge :status="story.status" />
                <p v-if="story.scheduleRefusal" class="mt-1 max-w-xs text-xs text-destructive">
                  {{ ui('Cannot go live.') }} {{ story.scheduleRefusal }}
                </p>
              </div>
            </TableCell>
            <TableCell class="text-xs text-muted-foreground">
              {{ story.status === 'scheduled' ? `⏱ ${formatWhen(story.publishAt)}` : formatWhen(story.publishedAt) }}
            </TableCell>
            <TableCell class="text-xs text-muted-foreground">
              <span>
                {{ story.readMinutes }} {{ ui('min ·') }} {{ story.words }} {{ ui('words') }}
                <Icon v-if="story.hasCover" :icon="ImageIcon" :size="12" class="ml-1 inline" />
                <Icon v-if="story.productCount" :icon="ShoppingBag" :size="12" class="ml-1 inline" />
              </span>
            </TableCell>
            <TableCell label="" class="text-right">
              <Button as-child size="sm" variant="ghost" tone="neutral" shape="square" class="pointer-coarse:size-11">
                <a
                  :href="store.links.preview(story.id)"
                  target="_blank"
                  rel="noopener"
                  :aria-label="ui('View {title}', { title: story.title })"
                  ><Icon :icon="Eye" :size="15"
                /></a>
              </Button>
            </TableCell>
          </TableRow>
        </TableBody>
      </Table>
      <p v-else-if="isUnavailable" class="query-label" role="status">
        {{ ui('Content unavailable. Try refreshing.') }}
      </p>
      <p v-else class="query-label">{{ ui('Story not found.') }}</p>
      <LoadMoreButton :loader="list.loader" class="mt-4" />
    </div>
  </section>
</template>
