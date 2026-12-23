<script setup lang="ts">
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ChannelBreachModel } from '../../../domain/marketing';

/** Defines props for the channel limits one text or image breaks. */
interface BreachListProps {
  /** The id a field names to be described by the list. */
  readonly id?: string;
  readonly breaches: readonly ChannelBreachModel[];
}

/** Renders the broken limits beside what breaks them, in the API's own words. */
defineOptions({ name: 'BreachList' });
const props = defineProps<BreachListProps>();
const { t } = useUiLocale();
</script>

<template>
  <ul v-if="props.breaches.length" :id="props.id" class="space-y-1 text-xs font-normal leading-5 text-warning">
    <li v-for="breach in props.breaches" :key="`${breach.channel} ${breach.limit}`">{{ t(breach.message) }}</li>
  </ul>
</template>
