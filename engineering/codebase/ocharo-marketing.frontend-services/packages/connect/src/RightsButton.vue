<script lang="ts">
import type { ButtonProps } from '@wod-sdk-beta/fe/presentation/actions';

/** Defines props for a button whose act the API opens only to some people; the rest are the SDK button's. */
export interface RightsButtonProps extends /* @vue-ignore */ Omit<ButtonProps, 'isDisabled'> {
  /** What the act needs. */
  readonly needs: 'edit' | 'approve';
  /** Why a person without approval access cannot run it, when more is to say than that. */
  readonly approversOnly?: string;
  readonly isDisabled?: boolean;
}
</script>

<script setup lang="ts">
import { computed } from 'vue';

import { Button } from '@wod-sdk-beta/fe/presentation/actions';

import { useRights } from './UseRights';
import { useUiLocale } from './UseUiLocale';

/** Renders a button that says why the signed-in person cannot run its act, and keeps the focus then. */
defineOptions({ name: 'RightsButton', inheritAttrs: false });
const props = defineProps<RightsButtonProps>();
defineSlots<{ default(): unknown; leading?(): unknown }>();
const { t } = useUiLocale();
const { editRefusal, approvalRefusal } = useRights(props.approversOnly);
const refusal = computed(() => (props.needs === 'edit' ? editRefusal.value : approvalRefusal.value));
</script>

<template>
  <!-- A right that is missing explains more than anything the page still lacks, so it is told first. -->
  <Button
    v-bind="$attrs"
    :is-disabled="props.isDisabled && refusal === null"
    :is-unavailable="refusal !== null"
    :unavailable-label="t(refusal)"
  >
    <template v-if="$slots.leading" #leading><slot name="leading" /></template>
    <slot />
  </Button>
</template>
