<script setup lang="ts">
import { computed, useTemplateRef } from 'vue';
import { useRoute } from 'vue-router';
import { Plus } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { LoadMoreButton } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion, SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import { SearchInput } from '@wod-sdk-beta/fe/presentation/forms';
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { AssetLookupExtensions } from '../../../application/assets';
import { useMarketingWorkspace } from '../../../application/common';
import { PostFilterType, readPostFilter, usePostList } from '../../../application/posts';
import { AssetPictureExtensions } from '../../../application/products';
import { MarketingExtensions, type DraftModel } from '../../../domain/marketing';
import StatusIndicator from '../../common/StatusIndicator.vue';
import PostActionsMenu from '../components/PostActionsMenu.vue';

/** Renders every saved post a page at a time, with its real review status. */
defineOptions({ name: 'PostsPage' });
/** @internal The filters in display order, each with what an empty list says. */
const Filters: readonly { readonly id: PostFilterType; readonly label: string; readonly empty: string }[] = [
  {
    id: PostFilterType.All,
    label: 'All',
    empty: 'No posts yet. Choose an existing product image and save your first post.',
  },
  { id: PostFilterType.Draft, label: 'Drafts', empty: 'No drafts wait for a review.' },
  { id: PostFilterType.Approved, label: 'Reviewed', empty: 'No reviewed posts yet. Open a draft to review it.' },
  { id: PostFilterType.Archived, label: 'Archived', empty: 'No archived posts.' },
];
const { t, formatDate } = useUiLocale();
const desk = useMarketingWorkspace();
const list = useTemplateRef<HTMLElement>('list');
const confirm = useTemplateRef<InstanceType<typeof ConfirmModal>>('confirm');
const { filter, search, searchText, loader, duplicate, archive, restore, remove } = usePostList(
  list,
  readPostFilter(useRoute().query.status),
);
const emptyTitle = computed(() =>
  searchText.value
    ? t('No post title here matches “{text}”.', { text: searchText.value })
    : t(Filters.find((item) => item.id === filter.value)?.empty),
);

/** Resolves the picture that stands for a post, `null` when it has none. */
function pictureOf(post: DraftModel): string | null {
  const [first] = post.mediaIds;
  if (first) return AssetLookupExtensions.find(desk.workspace.value, first).url;
  const product = desk.workspace.value?.products.find((item) => item.id === post.productId);
  return MarketingExtensions.productAsset(desk.workspace.value, product);
}

/** Deletes a post once the operator agrees. */
async function askRemove(post: DraftModel): Promise<void> {
  const accepted = await confirm.value?.confirm({
    title: 'Delete this post?',
    description: `“${post.title}” is removed for good with its earlier versions. The images stay.`,
    action: 'Delete post',
  });
  if (accepted) await remove(post);
}
</script>

<template>
  <div class="space-y-6">
    <div class="flex flex-wrap items-center justify-between gap-4">
      <div>
        <p class="text-xs uppercase tracking-widest text-primary">{{ t('Content library') }}</p>
        <h1 class="mt-2 font-editorial text-3xl">{{ t('Posts') }}</h1>
        <p class="mt-3 text-sm text-muted-foreground">
          {{ t('Every caption, selected image and reviewed variant in one place.') }}
        </p>
      </div>
      <RightsButton needs="edit" class="min-h-11 lg:min-h-0" @click="desk.navigate('/posts/new')"
        ><Icon :icon="Plus" :size="17" class="mr-2" />{{ t('New post') }}</RightsButton
      >
    </div>
    <div class="flex flex-wrap items-center justify-between gap-4">
      <div class="flex flex-wrap gap-1 rounded-lg bg-muted p-1" role="group" :aria-label="t('Posts to show')">
        <button
          v-for="item in Filters"
          :key="item.id"
          type="button"
          :class="[
            'min-h-11 rounded-md px-3 text-xs font-semibold sm:px-4 lg:min-h-9',
            filter === item.id ? 'bg-card shadow-sm' : 'text-muted-foreground',
          ]"
          :aria-pressed="filter === item.id"
          @click="filter = item.id"
        >
          {{ t(item.label) }}
        </button>
      </div>
      <SearchInput
        v-model="search"
        class="w-full sm:max-w-64"
        :placeholder="t('Find a post by its title…')"
        :aria-label="t('Find a post')"
      />
    </div>
    <DataRegion
      v-bind="loader.region.value"
      class="query-region"
      :empty-title="emptyTitle"
      :unavailable-title="t('The posts are not available right now')"
      :loading-label="t('Loading posts…')"
      @retry="loader.refresh"
    >
      <template #skeleton>
        <div class="grid gap-5 sm:grid-cols-2 xl:grid-cols-3">
          <div v-for="card in 3" :key="card" class="overflow-hidden rounded-2xl border border-border bg-card">
            <SkeletonState class="aspect-[4/3] w-full" />
            <div class="space-y-4 p-5">
              <SkeletonState class="h-6 w-2/3" /><SkeletonState class="h-5 w-full" /><SkeletonState class="h-5 w-1/2" />
            </div>
          </div>
        </div>
      </template>
      <ul ref="list" class="grid gap-5 sm:grid-cols-2 xl:grid-cols-3">
        <li
          v-for="(post, index) in loader.items.value"
          :key="post.id"
          v-bind="loader.itemAttrs(index)"
          class="relative min-w-0"
        >
          <button
            type="button"
            class="flex h-full w-full flex-col overflow-hidden rounded-2xl border border-border bg-card text-left transition hover:border-primary hover:shadow-paper"
            @click="desk.navigate(`/posts/${post.id}`)"
          >
            <span class="relative flex aspect-[4/3] w-full shrink-0 items-center justify-center bg-muted">
              <img
                v-if="pictureOf(post)"
                :src="AssetPictureExtensions.thumbnail(pictureOf(post) ?? '')"
                alt=""
                loading="lazy"
                class="absolute inset-5 h-[calc(100%-2.5rem)] w-[calc(100%-2.5rem)] object-contain"
                @error="AssetPictureExtensions.showOriginal($event, pictureOf(post) ?? '')"
              />
              <span v-else class="text-xs text-muted-foreground">{{ t('No image') }}</span>
            </span>
            <span class="block w-full p-5">
              <span class="mb-3 flex items-center justify-between">
                <StatusIndicator :status="post.status" /><span class="text-xs text-muted-foreground">{{
                  post.locale.toUpperCase()
                }}</span>
              </span>
              <span class="block break-words text-base font-semibold">{{ post.title }}</span>
              <span class="mt-2 line-clamp-2 text-xs leading-6 text-muted-foreground">{{
                post.caption || t('No text entered')
              }}</span>
              <span class="mt-4 block text-xs text-muted-foreground">{{
                t('{date} · revision {revision}', {
                  date: formatDate(post.updatedAt, { year: 'numeric' }),
                  revision: post.revision,
                })
              }}</span>
            </span>
          </button>
          <div class="absolute right-3 top-3">
            <PostActionsMenu
              :title="post.title"
              :is-archived="Boolean(post.archivedAt)"
              :is-disabled="desk.busy.value !== null"
              @duplicate="duplicate(post.id)"
              @archive="archive(post)"
              @restore="restore(post)"
              @remove="askRemove(post)"
            />
          </div>
        </li>
      </ul>
    </DataRegion>
    <LoadMoreButton :loader="loader" />
    <ConfirmModal ref="confirm" />
  </div>
</template>
