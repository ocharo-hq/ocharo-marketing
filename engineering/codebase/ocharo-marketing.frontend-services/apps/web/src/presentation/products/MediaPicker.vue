<script setup lang="ts">
import { FilePicker, type FilePickerProps } from '@wod-sdk-beta/fe/presentation/forms';
/** SDK 0.0.97 declares no `accept` on `FilePickerProps`; delete this adapter once it does. */
interface Props extends /* @vue-ignore */ FilePickerProps {
  accept?: string;
}
defineOptions({ name: 'MediaPicker' });
const props = defineProps<Props>();
const emit = defineEmits<{ 'files-change': [files: FileList | null] }>();
</script>
<template><FilePicker v-bind="props" @files-change="emit('files-change', $event)" /></template>
