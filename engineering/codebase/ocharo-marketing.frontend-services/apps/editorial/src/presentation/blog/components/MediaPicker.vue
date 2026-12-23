<script setup lang="ts">
import { computed } from 'vue';

import {
  SelectPicker,
  SelectPickerContent,
  SelectPickerItem,
  SelectPickerTrigger,
  SelectPickerValue,
} from '@wod-sdk-beta/fe/presentation/forms';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useBlogStore } from '../../../application/blog';
import type { MediaView } from '../../../domain/blog/BlogModels';

/** Defines props for the choice of one stored image. */
interface MediaPickerProps {
  readonly id?: string;
  readonly label: string;
  /** The chosen image's SHA-256. */
  readonly modelValue: string | null;
  readonly media: readonly MediaView[];
  readonly placeholder?: string;
  /** Whether the list offers no image at all. */
  readonly canClear?: boolean;
  readonly isDisabled?: boolean;
}

/** @internal The key of the row that picks no image. */
const NoImage = '';

/** Renders the image library as a searchable list of pictures with their file names. */
defineOptions({ name: 'MediaPicker', inheritAttrs: false });
const props = defineProps<MediaPickerProps>();
const emit = defineEmits<{ 'update:modelValue': [sha256: string | null] }>();
const { t } = useUiLocale();
const { links } = useBlogStore();
const options = computed(() => [
  ...(props.canClear ? [{ itemKey: NoImage, value: NoImage, label: t('No image') }] : []),
  ...props.media.map((image) => ({ itemKey: image.sha256, value: image.sha256, label: image.fileName })),
]);

function select(key: string | null): void {
  if (!props.isDisabled && key !== null && key !== (props.modelValue ?? NoImage))
    emit('update:modelValue', key || null);
}
</script>

<template>
  <SelectPicker
    :model-value="props.modelValue ?? (props.canClear ? NoImage : null)"
    :options="options"
    :is-disabled="props.isDisabled"
    @update:model-value="select"
  >
    <SelectPickerTrigger v-bind="{ ...$attrs, id: props.id, 'aria-label': t(props.label) }" class="min-w-0">
      <SelectPickerValue :placeholder="t(props.placeholder)" />
    </SelectPickerTrigger>
    <SelectPickerContent
      is-searchable
      variant="glass-outline"
      tone="neutral"
      radius="lg"
      padding="xs"
      :search-placeholder="t('Search…')"
      :no-results-label="t('No images')"
      class="z-[100] max-h-96 max-w-[calc(100vw-2rem)] overflow-y-auto"
    >
      <SelectPickerItem
        v-for="option in options"
        :key="option.itemKey"
        :item-key="option.itemKey"
        :label="option.label"
      >
        <span class="flex min-w-0 items-center gap-3">
          <img
            v-if="option.itemKey"
            :src="links.media(option.itemKey)"
            alt=""
            loading="lazy"
            decoding="async"
            class="size-11 shrink-0 rounded-md border border-border object-cover"
          />
          <span class="truncate">{{ option.label }}</span>
        </span>
      </SelectPickerItem>
    </SelectPickerContent>
  </SelectPicker>
</template>
