<script setup lang="ts">
import { useUiLocale } from './UseUiLocale';

/** Defines props for the frame's brand. */
interface OcharoBrandProps {
  /** The app's name, as an English message key. */
  readonly label: string;
  /** Whether only the mark fits. */
  readonly isRail: boolean;
}

/** Renders the Ocharo mark, with the app's name where the app menu is not there to show it. */
defineOptions({ name: 'OcharoBrand' });
const props = defineProps<OcharoBrandProps>();
const { t } = useUiLocale();
</script>

<template>
  <span class="oc-mark">O</span>
  <span v-if="!props.isRail" class="ms-2 truncate text-sm font-semibold">{{ t(props.label) }}</span>
</template>
