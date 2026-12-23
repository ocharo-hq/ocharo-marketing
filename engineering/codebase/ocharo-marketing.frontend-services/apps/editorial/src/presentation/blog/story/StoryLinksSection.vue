<script setup lang="ts">
import { computed, ref } from 'vue';

import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ArticleInput, CatalogueProduct, MediaView, StoryOption } from '../../../domain/blog/BlogModels';
import { isShownWith, StoryLimits } from '../../../domain/blog/BlogRules';
import ReadFailureNote from '../components/ReadFailureNote.vue';
import StoryCoverField from './StoryCoverField.vue';

/** Defines props for what a story links to. */
interface StoryLinksSectionProps {
  /** What tells one story's image tools from another's. */
  readonly storyKey: string;
  readonly media: readonly MediaView[];
  readonly products: readonly CatalogueProduct[];
  readonly stories: readonly StoryOption[];
  /** The lists whose last read failed. */
  readonly failed: { readonly media: boolean; readonly products: boolean; readonly stories: boolean };
  readonly canEdit: boolean;
  readonly isLocked: boolean;
  /** Stores a file; answers `null` when it was refused. */
  readonly upload: (file: File) => Promise<MediaView | null>;
}

/** Renders a story's cover, catalogue products, related stories and search texts. */
defineOptions({ name: 'StoryLinksSection' });
const draft = defineModel<ArticleInput>('draft', { required: true });
const props = defineProps<StoryLinksSectionProps>();
const emit = defineEmits<{
  imageBusy: [isBusy: boolean];
  pendingImageEdits: [hasEdits: boolean];
  imageStored: [media: MediaView];
  retry: [];
}>();
const { t: ui } = useUiLocale();
const isEditingImage = ref(false);
const productPick = ref('');
const isProductListFull = computed(() => draft.value.productIds.length >= StoryLimits.PieceCount);
/** Every place Atlas and Wear show; the Blog shows two, and a third only when it is stored already. */
const relatedSlots = computed(() =>
  (draft.value.publication ?? 'blog') === 'blog'
    ? Math.min(StoryLimits.RelatedCount, Math.max(2, draft.value.relatedSlugs.length))
    : StoryLimits.RelatedCount,
);
/** The stories the site shows beside this one, then the ones chosen before that it does not. */
const relatedOptions = computed(() => {
  const { publication, language, relatedSlugs, slug } = draft.value;
  const others = props.stories.filter((story) => story.slug !== slug);
  const shown = others.filter((story) => isShownWith(story, publication, language));
  const hidden = relatedSlugs.filter((chosen) => !shown.some((story) => story.slug === chosen));
  return [
    { value: '', label: '—' },
    ...shown.map((story) => ({ value: story.slug, label: story.title })),
    ...hidden.map((chosen) => ({
      value: chosen,
      label: ui('{title} (not shown on the site)', {
        title: others.find((story) => story.slug === chosen)?.title ?? chosen,
      }),
    })),
  ];
});
defineExpose({
  /** Closes the image tools; what they hold is dropped. */
  closeImageTools: () => (isEditingImage.value = false),
});

function chooseRelated(slot: number, value: string): void {
  if (props.isLocked) return;
  const next = [...draft.value.relatedSlugs];
  next[slot] = value;
  draft.value.relatedSlugs = [...new Set(next.filter(Boolean))];
}
function addProduct(): void {
  if (productPick.value && !isProductListFull.value && !draft.value.productIds.includes(productPick.value))
    draft.value.productIds.push(productPick.value);
  productPick.value = '';
}
</script>

<template>
  <section class="panel" aria-labelledby="links">
    <h2 id="links" class="font-editorial text-2xl">{{ ui('Cover, products and related stories') }}</h2>
    <div class="mt-4 grid gap-5" :class="isEditingImage ? 'lg:grid-cols-1' : 'lg:grid-cols-2'">
      <StoryCoverField
        v-model:draft="draft"
        v-model:is-editing="isEditingImage"
        :story-key="props.storyKey"
        :media="props.media"
        :has-media-failed="props.failed.media"
        :can-edit="props.canEdit"
        :is-locked="props.isLocked"
        :upload="props.upload"
        @busy="emit('imageBusy', $event)"
        @pending-edits="emit('pendingImageEdits', $event)"
        @image-stored="emit('imageStored', $event)"
        @retry-media="emit('retry')"
      />
      <div class="space-y-5">
        <div>
          <p class="label">{{ ui('Catalogue products (below the story)') }}</p>
          <div class="flex gap-2">
            <MarketingSelect
              v-model="productPick"
              :placeholder="props.products.length ? ui('Choose a product…') : ui('Catalogue disconnected')"
              :label="ui('Select product')"
              :options="
                props.products.map((p) => ({
                  value: p.id,
                  label: p.name + ' — ' + p.id,
                  disabled: p.id.length > StoryLimits.PieceIdLength,
                }))
              "
              :disabled="props.isLocked || isProductListFull"
            />
            <button type="button" class="btn-outline" :disabled="!productPick || isProductListFull" @click="addProduct">
              {{ ui('Add') }}
            </button>
          </div>
          <p v-if="isProductListFull" class="mt-1 text-xs text-muted-foreground">
            {{ ui('A story shows up to {count} products.', { count: StoryLimits.PieceCount }) }}
          </p>
          <ReadFailureNote
            v-if="props.failed.products"
            class="mt-1"
            message="The catalogue could not load."
            @retry="emit('retry')"
          />
          <ul class="mt-2 flex flex-wrap gap-2">
            <li v-for="(pid, index) in draft.productIds" :key="pid" class="chip bg-muted text-muted-foreground">
              {{ props.products.find((p) => p.id === pid)?.name ?? pid }}
              <button
                type="button"
                class="relative after:absolute after:-inset-3"
                :aria-label="ui('Remove {product}', { product: pid })"
                @click="draft.productIds.splice(index, 1)"
              >
                ×
              </button>
            </li>
          </ul>
        </div>
        <div>
          <p class="label">{{ ui('Keep reading (blank — automatic)') }}</p>
          <MarketingSelect
            v-for="slot in relatedSlots"
            :key="slot"
            class="mb-2"
            :model-value="draft.relatedSlugs[slot - 1] ?? ''"
            :label="ui('Related story {number}', { number: slot })"
            :options="relatedOptions"
            :disabled="props.isLocked"
            @update:model-value="chooseRelated(slot - 1, $event)"
          />
          <p class="text-xs text-muted-foreground">
            {{ ui('Published stories of the same publication and language.') }}
          </p>
          <ReadFailureNote
            v-if="props.failed.stories"
            class="mt-1"
            message="The other stories could not load."
            @retry="emit('retry')"
          />
        </div>
        <div>
          <p class="label">SEO</p>
          <input
            v-model="draft.seoTitle"
            class="field mb-2"
            :placeholder="ui('SEO title (optional)')"
            :aria-label="ui('SEO title')"
          />
          <textarea
            v-model="draft.seoDescription"
            rows="2"
            class="field"
            :placeholder="ui('SEO description (optional)')"
            :aria-label="ui('SEO description')"
          ></textarea>
        </div>
      </div>
    </div>
  </section>
</template>
