<script setup lang="ts">
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { DeliveryState } from '../../domain/marketing';
import { DeliveryStateDisplays, UnheardDescription } from './DeliveryStateDisplays';

/** Defines props for what a delivery's state means. */
interface DeliveryStateTextProps {
  readonly state: DeliveryState;
  /** Whether the last act on the delivery brought no answer. */
  readonly isUnheard: boolean;
  /** The delivery's own message; shown in the states that call for one. */
  readonly reason?: string | null;
}

/** Renders what a delivery's state means and why it stands there. */
defineOptions({ name: 'DeliveryStateText' });
const props = defineProps<DeliveryStateTextProps>();
const { t } = useUiLocale();
</script>

<template>
  <p v-if="props.isUnheard" class="mt-2 text-sm leading-6 text-warning" role="status">{{ t(UnheardDescription) }}</p>
  <p v-else class="mt-2 text-sm leading-6">{{ t(DeliveryStateDisplays[props.state].description) }}</p>
  <slot />
  <p v-if="DeliveryStateDisplays[props.state].showsReason && props.reason" class="mt-1 text-xs leading-6 text-warning">
    {{ t('Reason:') }} {{ t(props.reason) }}
  </p>
</template>
