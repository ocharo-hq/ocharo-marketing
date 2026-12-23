<script setup lang="ts">
import { InertPill } from '@wod-sdk-beta/fe/presentation/display';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { DeliveryState } from '../../domain/marketing';
import { DeliveryStateDisplays } from './DeliveryStateDisplays';

/** Defines props for the state of one planned post. */
interface DeliveryStateIndicatorProps {
  readonly state: DeliveryState;
}

/** Renders what happened to one planned post. */
defineOptions({ name: 'DeliveryStateIndicator' });
const props = defineProps<DeliveryStateIndicatorProps>();
const { t } = useUiLocale();
</script>

<template>
  <InertPill :variant="DeliveryStateDisplays[props.state].variant" size="sm" is-wrapping>{{
    t(DeliveryStateDisplays[props.state].label)
  }}</InertPill>
</template>
