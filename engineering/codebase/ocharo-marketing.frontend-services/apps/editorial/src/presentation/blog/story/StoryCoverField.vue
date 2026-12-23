<script setup lang="ts">
import { computed, ref, useTemplateRef, watch } from 'vue';
import { ImagePlus } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useBlogStore } from '../../../application/blog';
import type { ArticleInput, MediaView } from '../../../domain/blog/BlogModels';
import CoverImageEditor from '../components/CoverImageEditor.vue';
import MediaPicker from '../components/MediaPicker.vue';
import ReadFailureNote from '../components/ReadFailureNote.vue';

/** Defines props for a story's cover. */
interface StoryCoverFieldProps {
  /** What tells one story's image tools from another's. */
  readonly storyKey: string;
  readonly media: readonly MediaView[];
  readonly hasMediaFailed: boolean;
  readonly canEdit: boolean;
  /** Whether a write or a read of the story holds its fields. */
  readonly isLocked: boolean;
  /** Stores a file; answers `null` when it was refused. */
  readonly upload: (file: File) => Promise<MediaView | null>;
}

/** Renders a story's cover: a library image or an upload, its texts and the image tools. */
defineOptions({ name: 'StoryCoverField' });
const draft = defineModel<ArticleInput>('draft', { required: true });
/** Whether the image tools are open. */
const isEditing = defineModel<boolean>('isEditing', { required: true });
const props = defineProps<StoryCoverFieldProps>();
const emit = defineEmits<{
  busy: [isBusy: boolean];
  pendingEdits: [hasEdits: boolean];
  /** Fires with the image the tools stored. */
  imageStored: [media: MediaView];
  retryMedia: [];
}>();
const { t: ui } = useUiLocale();
const { links } = useBlogStore();
const input = useTemplateRef<HTMLInputElement>('input');
const isUploading = ref(false);
const isProcessing = ref(false);
const isBusy = computed(() => isUploading.value || isProcessing.value);
const isDisabled = computed(() => isBusy.value || props.isLocked);
const image = computed(() => props.media.find((media) => media.sha256 === draft.value.cover?.mediaSha256));
watch(isBusy, (value) => emit('busy', value), { flush: 'sync' });

function choose(sha256: string | null): void {
  if (sha256 && !isDisabled.value) draft.value.cover = { mediaSha256: sha256, alt: '', caption: '', cardClass: null };
}
async function onUpload(event: Event): Promise<void> {
  const file = (event.target as HTMLInputElement).files?.[0];
  const started = draft.value;
  if (!file || isDisabled.value) return;
  const former = started.cover?.mediaSha256;
  isUploading.value = true;
  try {
    const stored = await props.upload(file);
    if (stored && draft.value === started && started.cover?.mediaSha256 === former)
      started.cover = { mediaSha256: stored.sha256, alt: '', caption: '', cardClass: null };
  } finally {
    isUploading.value = false;
    if (input.value) input.value.value = '';
  }
}
function applyEdits(media: MediaView): void {
  const { cover } = draft.value;
  if (!cover || !isEditing.value || !props.canEdit) return;
  emit('imageStored', media);
  draft.value.cover = { ...cover, mediaSha256: media.sha256 };
  isEditing.value = false;
}
function remove(): void {
  isEditing.value = false;
  draft.value.cover = null;
}
</script>

<template>
  <div>
    <p class="label">{{ ui('Cover') }}</p>
    <div v-if="draft.cover" class="rounded-xl border border-border p-3">
      <img :src="links.media(draft.cover.mediaSha256, 900)" alt="" class="mx-auto max-h-56 object-contain" />
      <input
        v-model="draft.cover.alt"
        class="field mt-2"
        :placeholder="ui('Image description (alt)')"
        :aria-label="ui('Cover description')"
      />
      <input
        v-model="draft.cover.caption"
        class="field mt-2"
        :placeholder="ui('Caption (figcaption)')"
        :aria-label="ui('Cover caption')"
      />
      <button type="button" class="btn-ghost mt-2 text-destructive" :disabled="isDisabled" @click="remove">
        {{ ui('Remove cover') }}
      </button>
    </div>
    <div v-else class="rounded-xl border border-dashed border-border p-4 text-sm text-muted-foreground">
      {{ ui('A typographic cover will be used.') }}
      <div class="mt-2">
        <MediaPicker
          label="Choose from library"
          placeholder="Choose from library…"
          :model-value="null"
          :media="props.media"
          :is-disabled="isDisabled"
          @update:model-value="choose"
        />
      </div>
    </div>
    <ReadFailureNote
      v-if="props.hasMediaFailed"
      class="mt-2"
      message="The image library could not load."
      @retry="emit('retryMedia')"
    />
    <button
      v-if="image && !isEditing"
      type="button"
      class="btn-outline mt-2 mr-2"
      :disabled="isDisabled"
      @click="isEditing = true"
    >
      {{ ui('Edit image') }}
    </button>
    <button type="button" class="btn-outline mt-2" :disabled="isDisabled" @click="input?.click()">
      <Icon :icon="ImagePlus" :size="14" />{{ ui('Upload image') }}
    </button>
    <CoverImageEditor
      v-if="isEditing && image && draft.cover"
      :key="`${props.storyKey}-${image.sha256}`"
      :media="image"
      :alt="draft.cover.alt"
      :can-edit="props.canEdit"
      :disabled="props.isLocked"
      @busy="isProcessing = $event"
      @pending-edits="emit('pendingEdits', $event)"
      @applied="applyEdits"
      @close="isEditing = false"
    />
    <input ref="input" type="file" accept="image/png,image/jpeg,image/webp" class="hidden" @change="onUpload" />
  </div>
</template>
