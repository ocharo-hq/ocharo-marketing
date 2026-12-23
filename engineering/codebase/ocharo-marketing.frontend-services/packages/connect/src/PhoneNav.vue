<script lang="ts">
import type { Component } from 'vue';

/** Represents one destination in the phone's navigation. */
export interface PhoneNavEntry {
  readonly id: string;
  /** The label's English source. */
  readonly label: string;
  readonly icon: Component;
  /** The route it opens, or the address when `isExternal`. */
  readonly path: string;
  /** Whether it leaves the app for a new tab. */
  readonly isExternal?: boolean;
  /** How many new things wait there; none or zero shows nothing. */
  readonly newCount?: number;
}
</script>

<script setup lang="ts">
import { computed, ref } from 'vue';
import { Ellipsis, X } from 'lucide-vue-next';
import { RouterLink } from 'vue-router';

import { BottomNavMenu, BottomNavMenuItem } from '@wod-sdk-beta/fe/presentation/nav';
import { Modal, ModalContent, ModalTitle } from '@wod-sdk-beta/fe/presentation/overlays';

import { useUiLocale } from './UseUiLocale';

/** Defines props for the phone's navigation. */
interface PhoneNavProps {
  /** The open section's id, or `null` outside every section. */
  readonly current: string | null;
  /** The English source of the bar's accessible name. */
  readonly label: string;
  /** The English source of the More dialog's title. */
  readonly moreLabel: string;
  /** The sections on the bar, in display order. */
  readonly bar: readonly PhoneNavEntry[];
  /** The destinations behind More, in display order. */
  readonly more: readonly PhoneNavEntry[];
}

/** Renders the phone's bottom bar: the main sections, then More with every other destination. */
defineOptions({ name: 'PhoneNav' });
const props = defineProps<PhoneNavProps>();
const { t, formatNumber } = useUiLocale();
const moreOpen = ref(false);
/** Whether More holds the open section. */
const isMoreCurrent = computed(() => props.more.some((entry) => entry.id === props.current));
/** How many new things wait behind More. */
const moreNewCount = computed(() => props.more.reduce((sum, entry) => sum + (entry.newCount ?? 0), 0));
/** @internal The count's look on the bar and in More. */
const CountClass =
  'grid h-4.5 min-w-4.5 place-items-center rounded-full bg-primary px-1 text-[10px] font-semibold tabular-nums text-primary-foreground';

/** Names a destination with what is new there; `undefined` leaves the name to the visible label. */
function nameOf(label: string, newCount = 0): string | undefined {
  return newCount ? t('{label}, {count} new', { label: t(label), count: formatNumber(newCount) }) : undefined;
}
</script>

<template>
  <BottomNavMenu :is-fixed="false" variant="glass" v-bind="{ 'aria-label': t(props.label) }">
    <BottomNavMenuItem v-for="entry in props.bar" :key="entry.id" as-child :is-active="props.current === entry.id">
      <template #icon><component :is="entry.icon" :size="20" /></template>
      <template v-if="entry.newCount" #badge
        ><span aria-hidden="true" :class="CountClass">{{ formatNumber(entry.newCount) }}</span></template
      >
      <RouterLink :to="entry.path" :aria-label="nameOf(entry.label, entry.newCount)">{{ t(entry.label) }}</RouterLink>
    </BottomNavMenuItem>
    <BottomNavMenuItem as-child :is-active="isMoreCurrent">
      <template #icon><Ellipsis :size="20" /></template>
      <template v-if="moreNewCount" #badge
        ><span aria-hidden="true" :class="CountClass">{{ formatNumber(moreNewCount) }}</span></template
      >
      <button
        type="button"
        aria-haspopup="dialog"
        :aria-expanded="moreOpen"
        :aria-label="nameOf('More', moreNewCount)"
        @click="moreOpen = true"
      >
        {{ t('More') }}
      </button>
    </BottomNavMenuItem>
  </BottomNavMenu>
  <Modal v-model:open="moreOpen">
    <ModalContent
      v-if="moreOpen"
      variant="glass-menu"
      class="flex max-h-dvh flex-col gap-4 overflow-y-auto p-5 pt-[calc(1.25rem+env(safe-area-inset-top))] text-foreground sm:max-w-md sm:rounded-2xl"
    >
      <div class="flex items-center justify-between gap-3">
        <ModalTitle class="text-lg font-semibold">{{ t(props.moreLabel) }}</ModalTitle>
        <button
          type="button"
          class="grid size-11 place-items-center rounded-xl text-muted-foreground hover:bg-muted hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          :aria-label="t('Close')"
          @click="moreOpen = false"
        >
          <X :size="20" aria-hidden="true" />
        </button>
      </div>
      <nav :aria-label="t(props.moreLabel)">
        <ul role="list" class="flex flex-col gap-1">
          <li v-for="entry in props.more" :key="entry.id">
            <component
              :is="entry.isExternal ? 'a' : RouterLink"
              v-bind="entry.isExternal ? { href: entry.path, target: '_blank', rel: 'noopener' } : { to: entry.path }"
              :aria-current="props.current === entry.id ? 'page' : undefined"
              :aria-label="nameOf(entry.label, entry.newCount)"
              class="flex min-h-12 items-center gap-3 rounded-xl px-3 text-sm font-medium transition-colors hover:bg-muted focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring aria-[current=page]:bg-primary-soft aria-[current=page]:text-primary-soft-foreground"
              @click="moreOpen = false"
            >
              <span class="oc-app-icon"><component :is="entry.icon" :size="18" /></span>{{ t(entry.label) }}
              <span v-if="entry.isExternal" class="sr-only">{{ t('(opens in a new tab)') }}</span>
              <span v-if="entry.newCount" aria-hidden="true" class="ms-auto" :class="CountClass">{{
                formatNumber(entry.newCount)
              }}</span>
            </component>
          </li>
        </ul>
      </nav>
    </ModalContent>
  </Modal>
</template>
