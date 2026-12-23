<script setup lang="ts">
import { computed } from 'vue';

import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { AssetLookupExtensions } from '../../../application/assets';
import { useMarketingWorkspace } from '../../../application/common';
import { AssetPictureExtensions } from '../../../application/products';
import { MarketingExtensions, PostExtensions, type ChannelBreachModel } from '../../../domain/marketing';
import BreachList from './BreachList.vue';

/** Defines props for the images of a post. */
interface PostImagesProps {
  readonly mediaIds: readonly string[];
  /** The limits the stored version breaks. */
  readonly breaches: readonly ChannelBreachModel[];
}

/** Renders the images a post goes out with, in their order, each beside the limits it breaks. */
defineOptions({ name: 'PostImages' });
const props = defineProps<PostImagesProps>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const images = computed(() => props.mediaIds.map((id) => AssetLookupExtensions.find(desk.workspace.value, id)));
/** The limits the images break together, a missing one included. */
const sharedBreaches = computed(() => PostExtensions.imageBreaches(props.breaches, null));
</script>

<template>
  <section class="space-y-3" :aria-label="t('Images added to post')">
    <BreachList :breaches="sharedBreaches" />
    <div v-if="images.length" class="rounded-xl border border-border p-3">
      <p class="mb-2 text-xs font-semibold">
        {{ images.length === 1 ? t('Image added to post') : t('Images added to post') }}
      </p>
      <ol class="space-y-3">
        <li
          v-for="(image, index) in images"
          :key="image.id"
          :class="index ? 'flex items-start gap-3 border-t border-border pt-3' : ''"
        >
          <a :href="image.url" target="_blank" rel="noopener noreferrer" class="block shrink-0">
            <img
              :src="AssetPictureExtensions.thumbnail(image.url)"
              :alt="t('Image {number}: {name}', { number: index + 1, name: image.fileName })"
              loading="lazy"
              :class="['rounded-lg bg-muted object-contain', index ? 'h-20 w-16' : 'max-h-56 w-full']"
              @error="AssetPictureExtensions.showOriginal($event, image.url)"
            />
          </a>
          <div :class="['min-w-0 text-xs leading-5', index ? '' : 'mt-2']">
            <p class="break-words">{{ images.length > 1 ? `${index + 1}. ` : '' }}{{ image.fileName }}</p>
            <p v-if="image.role" class="text-muted-foreground">
              {{ t(MarketingExtensions.assetRoleLabel(image.role)) }}
            </p>
            <p v-if="image.archivedAt" class="text-warning">
              {{ t('This image is archived. Restore it, or choose another one, to save the post.') }}
            </p>
            <BreachList :breaches="PostExtensions.imageBreaches(props.breaches, image.id)" />
          </div>
        </li>
      </ol>
      <p class="mt-3 text-xs leading-5 text-muted-foreground">
        {{ t('Review and export use these exact images; open one for its original.') }}
      </p>
    </div>
    <p v-else class="rounded-lg bg-muted p-3 text-xs leading-5 text-muted-foreground">
      {{ t('No image yet. Choose a library image or prepare a new card.') }}
    </p>
  </section>
</template>
