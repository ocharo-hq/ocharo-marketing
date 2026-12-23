<script setup lang="ts">
import { ref, useTemplateRef } from 'vue';
import { Upload } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useBlogStore } from '../../../application/blog';
import type { MediaView } from '../../../domain/blog/BlogModels';
import MediaPicker from './MediaPicker.vue';

/** Defines props for one image of the public site. */
interface SettingsImageFieldProps {
  readonly id: string;
  readonly label: string;
  /** The chosen image's SHA-256. */
  readonly modelValue: string | null;
  /** The image's description; omit it for an image that needs none. */
  readonly alt?: string;
  readonly media: readonly MediaView[];
  readonly isDisabled: boolean;
  /** Stores a file; answers `null` when it was refused. */
  readonly upload: (file: File) => Promise<MediaView | null>;
}

/** Renders one site image: the library, an upload that selects its file, a preview and the description. */
defineOptions({ name: 'SettingsImageField' });
const props = defineProps<SettingsImageFieldProps>();
const emit = defineEmits<{
  'update:modelValue': [sha256: string | null];
  'update:alt': [alt: string];
  busy: [isBusy: boolean];
}>();
const { t: ui } = useUiLocale();
const { links } = useBlogStore();
const input = useTemplateRef<HTMLInputElement>('input');
const isUploading = ref(false);

/** Selects an image; the former image's description does not describe it. */
function select(sha256: string | null): void {
  if (sha256 === props.modelValue) return;
  emit('update:modelValue', sha256);
  if (props.alt !== undefined) emit('update:alt', '');
}
async function onUpload(event: Event): Promise<void> {
  const file = (event.target as HTMLInputElement).files?.[0];
  if (!file || isUploading.value) return;
  isUploading.value = true;
  emit('busy', true);
  try {
    const stored = await props.upload(file);
    if (stored) select(stored.sha256);
  } finally {
    isUploading.value = false;
    emit('busy', false);
    if (input.value) input.value.value = '';
  }
}
</script>

<template>
  <div>
    <label class="label" :for="props.id">{{ ui(props.label) }}</label>
    <div class="flex items-center gap-2">
      <MediaPicker
        :id="props.id"
        class="min-w-0 flex-1"
        :label="props.label"
        :model-value="props.modelValue"
        :media="props.media"
        :is-disabled="props.isDisabled || isUploading"
        can-clear
        @update:model-value="select"
      />
      <Button
        class="shrink-0"
        variant="outline"
        tone="neutral"
        :is-loading="isUploading"
        :is-disabled="props.isDisabled"
        :aria-label="ui('Upload: {image}', { image: ui(props.label) })"
        @click="input?.click()"
      >
        <template #leading><Icon :icon="Upload" :size="14" /></template>
        {{ ui('Upload') }}
      </Button>
      <input ref="input" type="file" accept="image/png,image/jpeg,image/webp" class="hidden" @change="onUpload" />
    </div>
    <template v-if="props.modelValue">
      <img
        :src="links.media(props.modelValue)"
        alt=""
        loading="lazy"
        class="mt-2 max-h-32 rounded-lg border border-border object-contain"
      />
      <template v-if="props.alt !== undefined">
        <label class="label mt-2" :for="`${props.id}-alt`">{{ ui('Image description (alt)') }}</label>
        <input
          :id="`${props.id}-alt`"
          :value="props.alt"
          class="field"
          required
          aria-required="true"
          :placeholder="ui('What the picture shows')"
          @input="emit('update:alt', ($event.target as HTMLInputElement).value)"
        />
      </template>
    </template>
  </div>
</template>
