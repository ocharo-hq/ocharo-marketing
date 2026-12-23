<script setup lang="ts">
import { computed } from 'vue';
import { RouterLink } from 'vue-router';
import { SidebarMenu, SidebarMenuItem, SidebarMenuSection } from '@wod-sdk-beta/fe/presentation/nav';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import {
  MarketingGroupLabels,
  MarketingSectionGroup,
  MarketingSections,
  type MarketingSection,
} from '../../domain/shared/MarketingSections';
import { SectionIcons } from './ShellIcons';

/** Renders Marketing's sidebar: Create, Plan, Results and Settings, each under its heading. */
defineOptions({ name: 'MarketingNav' });
const props = withDefaults(
  defineProps<{
    current: MarketingSection | null;
    collapsed: boolean;
    /** How many posts are saved. */
    draftCount?: number;
    /** How many enquiries nobody has answered. */
    newInquiryCount?: number;
  }>(),
  { draftCount: 0, newInquiryCount: 0 },
);
const { t, formatNumber } = useUiLocale();
/** The number beside a section, with what it counts; a section without one shows none. */
const badges = computed<Partial<Record<MarketingSection, { readonly count: number; readonly label: string }>>>(() => ({
  posts: { count: props.draftCount, label: 'saved' },
  inquiries: { count: props.newInquiryCount, label: 'unanswered' },
}));
const groups = computed(() =>
  Object.values(MarketingSectionGroup).map((group) => ({
    group,
    label: MarketingGroupLabels[group],
    sections: MarketingSections.filter((section) => section.group === group),
  })),
);
const labelClass = computed(() => (props.collapsed ? 'sr-only' : 'min-w-0 flex-1 truncate text-start'));
</script>

<template>
  <SidebarMenu
    v-bind="{ 'aria-label': t('Marketing sections') }"
    :is-collapsed="props.collapsed"
    class="min-h-0 flex-1 overflow-y-auto overflow-x-hidden py-3 [scrollbar-width:thin]"
  >
    <SidebarMenuSection
      v-for="(entry, index) in groups"
      :key="entry.group"
      :label="t(entry.label)"
      :class="index > 0 ? 'mt-3' : undefined"
    >
      <SidebarMenuItem
        v-for="section in entry.sections"
        :key="section.id"
        as-child
        :is-active="props.current === section.id"
      >
        <template #icon><component :is="SectionIcons[section.id]" :size="17" /></template>
        <RouterLink :to="section.path" :title="props.collapsed ? t(section.label) : undefined"
          ><span :class="labelClass">{{ t(section.label) }}</span></RouterLink
        >
        <template v-if="badges[section.id]?.count" #trailing
          ><span class="rounded-full bg-muted px-2 py-0.5 text-[10px] font-semibold tabular-nums text-muted-foreground"
            >{{ formatNumber(badges[section.id]!.count)
            }}<span class="sr-only">{{ ` ${t(badges[section.id]!.label)}` }}</span></span
          ></template
        >
      </SidebarMenuItem>
    </SidebarMenuSection>
  </SidebarMenu>
</template>
