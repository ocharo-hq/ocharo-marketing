<script setup lang="ts">
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

/** Defines props for the note of a list that could not load. */
interface ReadFailureNoteProps {
  /** Which list is missing. */
  readonly message: string;
}

/** Renders a list's failed read with a way to try again. */
defineOptions({ name: 'ReadFailureNote' });
const props = defineProps<ReadFailureNoteProps>();
const emit = defineEmits<{ retry: [] }>();
const { t } = useUiLocale();
</script>

<template>
  <p role="status" class="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
    {{ t(props.message) }}
    <Button size="xs" variant="outline" @click="emit('retry')">{{ t('Retry') }}</Button>
  </p>
</template>
