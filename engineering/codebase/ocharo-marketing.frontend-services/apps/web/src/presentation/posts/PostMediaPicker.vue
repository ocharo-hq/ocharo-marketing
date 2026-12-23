<script setup lang="ts">
import { computed, ref, useTemplateRef } from 'vue';

import { toggleItem } from '@wod-sdk-beta/fe/foundation/collections';
import { LoadMoreButton } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion, SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import { SearchInput } from '@wod-sdk-beta/fe/presentation/forms';
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { AssetLookupExtensions, useAssetLibrary, type ShownAsset } from '../../application/assets';
import { useMarketingWorkspace } from '../../application/common';
import { AssetPictureExtensions } from '../../application/products';
import { MarketingExtensions, PostExtensions, type AssetModel, type ChannelBreachModel } from '../../domain/marketing';
import AssetActionsMenu from '../common/AssetActionsMenu.vue';
import { createDeleteImageQuestion } from '../common/AssetQuestions';

/** Defines props for the images a post chooses from. */
interface PostMediaPickerProps {
  /** The images of the post's product. */
  readonly productAssetIds: readonly string[];
  /** The limits the stored version breaks. */
  readonly breaches: readonly ChannelBreachModel[];
}

/** Renders the product's images and the whole library, with the acts that keep the library tidy. */
defineOptions({ name: 'PostMediaPicker' });
/** @internal The parts of the library, in display order. */
const Views = [
  { id: 'product', label: 'This product' },
  { id: 'all', label: 'All images' },
  { id: 'archived', label: 'Archived' },
] as const;
const props = defineProps<PostMediaPickerProps>();
/** The chosen images, in the order they go out. */
const selected = defineModel<string[]>({ required: true });
const { t } = useUiLocale();
const { editRefusal } = useRights();
const desk = useMarketingWorkspace();
const isOpen = ref(false);
const view = ref<(typeof Views)[number]['id']>('product');
const isLibrary = computed(() => view.value !== 'product');
const isArchived = computed(() => view.value === 'archived');
const list = useTemplateRef<HTMLElement>('list');
const confirm = useTemplateRef<InstanceType<typeof ConfirmModal>>('confirm');
const { search, loader, archive, restore, remove } = useAssetLibrary({
  list,
  isArchived,
  isEnabled: () => isOpen.value && isLibrary.value,
});
/** The product's open images, and whatever the post already holds. */
const ownImages = computed<ShownAsset[]>(() => {
  const ids = [...new Set([...props.productAssetIds, ...selected.value])];
  return ids
    .map((id) => AssetLookupExtensions.find(desk.workspace.value, id))
    .filter((image) => !image.archivedAt || selected.value.includes(image.id));
});

/** Adds an image after the chosen ones, or takes it out. */
function toggle(id: string): void {
  selected.value = toggleItem(selected.value, id);
}

/** Names an image for its button: its place in the post, then its file. */
function placeOf(id: string): string {
  return selected.value.includes(id) ? `${selected.value.indexOf(id) + 1}. ` : '';
}

/** Whether a limit names this image. */
function isRefused(id: string): boolean {
  return selected.value.includes(id) && PostExtensions.imageBreaches(props.breaches, id).length > 0;
}

/** Deletes an image once the operator agrees. */
async function askRemove(asset: AssetModel): Promise<void> {
  if (await confirm.value?.confirm(createDeleteImageQuestion(asset))) await remove(asset);
}
</script>

<template>
  <details
    class="rounded-xl border border-border px-4"
    @toggle="isOpen = ($event.currentTarget as HTMLDetailsElement).open"
  >
    <summary class="cursor-pointer py-4 text-xs font-semibold">
      {{ t('Choose images · {count} chosen', { count: selected.length }) }}
    </summary>
    <div class="space-y-3 pb-4">
      <p class="text-xs leading-5 text-muted-foreground">
        {{ t('Choose a product photo, uploaded image or prepared card. Your selection order is preserved.') }}
      </p>
      <div class="flex flex-wrap gap-1 rounded-lg bg-muted p-1" role="group" :aria-label="t('Images to show')">
        <button
          v-for="item in Views"
          :key="item.id"
          type="button"
          :class="[
            'min-h-11 rounded-md px-3 text-xs font-semibold lg:min-h-8 lg:px-2',
            view === item.id ? 'bg-card shadow-sm' : 'text-muted-foreground',
          ]"
          :aria-pressed="view === item.id"
          @click="view = item.id"
        >
          {{ t(item.label) }}
        </button>
      </div>
      <ul v-if="!isLibrary" class="grid max-h-80 grid-cols-2 gap-2 overflow-y-auto p-0.5">
        <li v-for="image in ownImages" :key="image.id" class="min-w-0">
          <button
            type="button"
            :disabled="editRefusal !== null"
            :aria-pressed="selected.includes(image.id)"
            :aria-label="image.fileName"
            :class="[
              'flex h-full w-full flex-col rounded-lg border p-2 text-left',
              isRefused(image.id)
                ? 'border-warning bg-warning-soft'
                : selected.includes(image.id)
                  ? 'border-primary bg-primary-soft'
                  : 'border-border',
            ]"
            @click="toggle(image.id)"
          >
            <img
              :src="AssetPictureExtensions.thumbnail(image.url)"
              alt=""
              class="h-24 w-full object-contain"
              loading="lazy"
              @error="AssetPictureExtensions.showOriginal($event, image.url)"
            />
            <span class="mt-1 block w-full truncate text-[10px]">{{ placeOf(image.id) }}{{ image.fileName }}</span>
            <span class="block w-full truncate text-[10px] text-muted-foreground">{{
              t(MarketingExtensions.assetRoleLabel(image.role))
            }}</span>
          </button>
        </li>
      </ul>
      <p v-if="!isLibrary && !ownImages.length" class="text-xs leading-5 text-muted-foreground">
        {{ t('This product has no images. Look in All images.') }}
      </p>
      <template v-if="isLibrary">
        <SearchInput v-model="search" :placeholder="t('Find a file…')" :aria-label="t('Find an image')" />
        <div class="max-h-96 overflow-y-auto p-0.5">
          <DataRegion
            v-bind="loader.region.value"
            :empty-title="
              search.trim()
                ? t('No image matches this search.')
                : isArchived
                  ? t('No archived images.')
                  : t('No images yet. Add the first one in Products.')
            "
            :unavailable-title="t('The images are not available right now')"
            @retry="loader.refresh"
          >
            <template #skeleton>
              <div class="grid grid-cols-2 gap-2">
                <SkeletonState v-for="index in 4" :key="index" class="h-36 w-full" />
              </div>
            </template>
            <ul ref="list" class="grid grid-cols-2 gap-2">
              <li
                v-for="(asset, index) in loader.items.value"
                :key="asset.id"
                v-bind="loader.itemAttrs(index)"
                class="relative min-w-0"
              >
                <button
                  type="button"
                  :aria-pressed="selected.includes(asset.id)"
                  :aria-label="asset.fileName"
                  :disabled="isArchived || editRefusal !== null"
                  :class="[
                    'flex h-full w-full flex-col rounded-lg border p-2 text-left',
                    selected.includes(asset.id) ? 'border-primary bg-primary-soft' : 'border-border',
                  ]"
                  @click="toggle(asset.id)"
                >
                  <img
                    :src="AssetPictureExtensions.thumbnail(asset.url)"
                    alt=""
                    class="h-24 w-full object-contain"
                    loading="lazy"
                    @error="AssetPictureExtensions.showOriginal($event, asset.url)"
                  />
                  <span class="mt-1 block w-full truncate pr-9 text-[10px]"
                    >{{ placeOf(asset.id) }}{{ asset.fileName }}</span
                  >
                  <span class="block w-full truncate pr-9 text-[10px] text-muted-foreground">{{
                    t(MarketingExtensions.assetRoleLabel(asset.role))
                  }}</span>
                </button>
                <AssetActionsMenu
                  class="absolute right-0 bottom-0"
                  :file-name="asset.fileName"
                  :is-archived="isArchived"
                  :is-chosen="selected.includes(asset.id)"
                  @archive="archive(asset)"
                  @restore="restore(asset)"
                  @remove="askRemove(asset)"
                />
              </li>
            </ul>
          </DataRegion>
          <LoadMoreButton :loader="loader" />
        </div>
      </template>
    </div>
    <ConfirmModal ref="confirm" />
  </details>
</template>
