<script setup lang="ts">
import { computed, onScopeDispose, ref, watch } from 'vue';

import { TagsInput } from '@wod-sdk-beta/fe/presentation/forms';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { normalizeTags } from '../../../domain/blog/BlogRules';

/** Defines props for one labelled list of tags. */
interface TagsFieldProps {
  readonly id: string;
  readonly label: string;
  readonly modelValue: readonly string[];
  readonly isDisabled?: boolean;
}

/** Renders a labelled list of tags; Enter, a comma or leaving the field adds what was typed. */
defineOptions({ name: 'TagsField' });
const props = defineProps<TagsFieldProps>();
const emit = defineEmits<{
  'update:modelValue': [tags: string[]];
  /** Fires when text that is not a tag yet appears or goes. */
  pendingText: [isPending: boolean];
}>();
const { t } = useUiLocale();
const text = ref('');
const isPending = computed(() => text.value.trim() !== '');
watch(isPending, (value) => emit('pendingText', value), { flush: 'sync' });
onScopeDispose(() => isPending.value && emit('pendingText', false));

function setTags(tags: readonly string[]): void {
  emit('update:modelValue', normalizeTags(tags));
}

/** Keeps the typed text; a pasted list, or a comma a phone keyboard sends as text, adds its complete tags. */
function setText(value: string): void {
  const parts = value.split(',');
  const rest = parts.pop() ?? '';
  if (parts.length) setTags([...props.modelValue, ...parts]);
  text.value = parts.length ? rest.trimStart() : rest;
}
</script>

<template>
  <div>
    <label class="label" :for="props.id">{{ t(props.label) }}</label>
    <TagsInput
      :id="props.id"
      :model-value="props.modelValue"
      :input-value="text"
      :is-disabled="props.isDisabled"
      :placeholder="t('Type one, then a comma or Enter')"
      can-add-duplicates
      @update:model-value="setTags"
      @update:input-value="setText"
    />
  </div>
</template>
