<script setup lang="ts">
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { DeliveryExtensions, type PublicationAttemptModel } from '../../../domain/marketing';
import { DeliveryStateDisplays } from '../DeliveryStateDisplays';

/** Defines props for the earlier deliveries of one plan. */
interface DeliveryAttemptsProps {
  readonly attempts: readonly PublicationAttemptModel[];
}

/** Renders the deliveries a later queue action replaced, oldest first. */
defineOptions({ name: 'DeliveryAttempts' });
const props = defineProps<DeliveryAttemptsProps>();
const { t, formatDate } = useUiLocale();
</script>

<template>
  <details v-if="props.attempts.length" class="mt-1 text-xs">
    <summary class="cursor-pointer py-3.5 font-semibold text-primary">
      {{ t('Earlier attempts ({count})', { count: props.attempts.length }) }}
    </summary>
    <ol class="space-y-3">
      <li v-for="attempt in props.attempts" :key="attempt.operationId" class="border-l-2 border-border pl-3">
        <p class="font-semibold">
          {{ formatDate(attempt.updatedAt, { hour: '2-digit', minute: '2-digit' }) }} ·
          {{ t(DeliveryStateDisplays[DeliveryExtensions.stateOfAttempt(attempt)].label) }}
        </p>
        <p v-if="attempt.message" class="mt-1 leading-6 text-muted-foreground">{{ t(attempt.message) }}</p>
      </li>
    </ol>
  </details>
</template>
