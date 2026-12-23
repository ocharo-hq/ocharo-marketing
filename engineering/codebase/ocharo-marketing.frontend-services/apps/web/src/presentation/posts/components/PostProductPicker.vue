<script setup lang="ts">
import { computed, ref } from 'vue';

import { SearchInput } from '@wod-sdk-beta/fe/presentation/forms';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import type { PostEditor } from '../../../application/posts';
import { AssetPictureExtensions } from '../../../application/products';
import { MarketingExtensions, type ProductModel } from '../../../domain/marketing';

/** Defines props for the product of a post. */
interface PostProductPickerProps {
  readonly editor: PostEditor;
}

/** Renders the listed products to choose from, and the post's own when it was withdrawn. */
defineOptions({ name: 'PostProductPicker' });
/** @internal How many products fit without a search. */
const SearchThreshold = 6;
const props = defineProps<PostProductPickerProps>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const { form, product, chooseProduct } = props.editor;
const search = ref('');
const listed = computed(() => MarketingExtensions.listedProducts(desk.workspace.value));
const shown = computed(() => {
  const term = search.value.trim().toLocaleLowerCase();
  return listed.value.filter((item) => `${item.name} ${item.category} ${item.id}`.toLocaleLowerCase().includes(term));
});

/** Resolves a product's image address, `null` when its image is missing. */
function picture(item: ProductModel): string | null {
  return MarketingExtensions.productAsset(desk.workspace.value, item);
}
</script>

<template>
  <div class="space-y-3">
    <p
      v-if="product?.withdrawnAt"
      class="rounded-lg bg-warning-soft p-3 text-xs leading-5 text-warning-soft-foreground"
    >
      {{
        t('{name} was withdrawn from the catalogue. Choose another product to save, review or plan this post.', {
          name: product.name,
        })
      }}
    </p>
    <SearchInput
      v-if="listed.length > SearchThreshold"
      v-model="search"
      :placeholder="t('Find a product…')"
      :aria-label="t('Find a product')"
    />
    <div class="max-h-96 space-y-2 overflow-y-auto p-0.5">
      <button
        v-for="item in shown"
        :key="item.id"
        type="button"
        :class="[
          'flex w-full items-center gap-3 rounded-xl border p-2 text-left',
          form.productId === item.id ? 'border-primary bg-primary-soft' : 'border-border hover:bg-muted',
        ]"
        :aria-pressed="form.productId === item.id"
        @click="chooseProduct(item.id)"
      >
        <img
          v-if="picture(item)"
          :src="AssetPictureExtensions.thumbnail(picture(item) ?? '')"
          alt=""
          loading="lazy"
          class="h-14 w-12 rounded-md bg-muted object-contain"
          @error="AssetPictureExtensions.showOriginal($event, picture(item) ?? '')"
        />
        <span v-else class="h-14 w-12 rounded-md bg-muted" />
        <span class="min-w-0">
          <span class="block text-xs font-semibold">{{ item.name }}</span>
          <span class="mt-1 block text-xs text-muted-foreground">{{ item.category }}</span>
        </span>
      </button>
    </div>
    <p v-if="!shown.length" class="text-xs leading-5 text-muted-foreground">
      {{ listed.length ? t('No matching product found.') : t('No products yet. Refresh them in Products.') }}
    </p>
  </div>
</template>
