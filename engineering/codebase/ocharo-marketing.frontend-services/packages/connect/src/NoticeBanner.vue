<script setup lang="ts">
import { X } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';

import { integrationIdentityChanged } from './session';
import { useUiLocale } from './UseUiLocale';

/** Defines props for the confirmation above a page. */
interface NoticeBannerProps {
  /** The English source of the notice; nothing renders without one. */
  readonly message: string | null;
}

/** Renders the last action's confirmation above the page until it is dismissed. */
defineOptions({ name: 'NoticeBanner' });
const props = defineProps<NoticeBannerProps>();
const emit = defineEmits<{ dismiss: [] }>();
const { t } = useUiLocale();
</script>

<template>
  <div
    v-if="props.message && !integrationIdentityChanged"
    role="status"
    class="mb-6 flex items-start justify-between gap-4 rounded-xl border border-success/20 bg-success-soft px-5 py-4 text-sm text-success-soft-foreground"
  >
    <p class="leading-6">{{ t(props.message) }}</p>
    <button
      type="button"
      class="-my-2.5 -mr-3 flex size-11 shrink-0 items-center justify-center rounded lg:m-0 lg:size-7"
      :aria-label="t('Dismiss message')"
      @click="emit('dismiss')"
    >
      <Icon :icon="X" :size="15" />
    </button>
  </div>
</template>
