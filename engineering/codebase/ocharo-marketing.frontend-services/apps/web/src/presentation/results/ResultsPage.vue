<script setup lang="ts">
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';
import { computed, useTemplateRef, watch } from 'vue';
import { ArrowUpRight, BarChart3, Link2 } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button, LoadMoreButton } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion } from '@wod-sdk-beta/fe/presentation/feedback';
import { useMarketingWorkspace } from '../../application/common';
import { useShownItems } from '../../application/products';
import { useSavedMetrics } from '../../application/results';
import StatusIndicator from '../common/StatusIndicator.vue';
import ObservedMetricsPanel from './ObservedMetricsPanel.vue';
import ManualEngagementPanel from './ManualEngagementPanel.vue';
import { metricLabel } from './MetricLabels';
const { t: ui, formatNumber, formatDate } = useUiLocale();

/** Presents observations only when actual channel evidence exists. */
defineOptions({ name: 'ResultsPage' });
const desk = useMarketingWorkspace();
const workspace = desk.workspace;
/** Published entries are separate from planned posts. */
const published = computed(
  () => workspace.value?.schedules.filter((item) => ['published', 'accepted', 'unknown'].includes(item.status)) ?? [],
);
/** How much of every plan the workspace holds, `null` while it holds them all. */
const uncovered = computed(() => {
  const shown = workspace.value?.schedules.length ?? 0;
  const total = workspace.value?.totals?.schedules ?? shown;
  return total > shown ? { shown: formatNumber(shown), total: formatNumber(total) } : null;
});
const planList = useTemplateRef<HTMLElement>('planList');
const { caches, isLoading, hasFailed, load } = useSavedMetrics();
const { loader: planLoader, shown: shownPlans } = useShownItems({
  items: () => published.value,
  key: (plan) => plan.id,
  list: planList,
});
/** Reads every plan's saved metrics once there is a published plan to show them for. */
watch(
  () => published.value.length > 0,
  (hasPublished) => {
    if (hasPublished && !caches.value) void load();
  },
  { immediate: true },
);
</script>

<template>
  <div class="space-y-7">
    <div class="flex flex-wrap items-start justify-between gap-5">
      <div>
        <p class="text-xs uppercase tracking-widest text-primary">{{ ui('Results') }}</p>
        <h1 class="mt-2 font-editorial text-3xl">{{ ui('What interested people?') }}</h1>
        <p class="mt-3 max-w-xl text-sm leading-7 text-muted-foreground">
          {{ ui('Metrics appear when actual observations exist. Missing data is not zero.') }}
        </p>
      </div>
      <Button variant="outline" class="min-h-11" @click="desk.navigate('/connections')"
        ><Icon :icon="Link2" :size="16" class="mr-2" />{{ ui('Channels') }}</Button
      >
    </div>
    <ManualEngagementPanel />
    <div v-if="workspace?.metrics.length && !published.length" class="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
      <article
        v-for="metric in workspace.metrics"
        :key="`${metric.channel}:${metric.name}`"
        class="rounded-2xl border border-border bg-card p-6"
      >
        <div class="flex items-start justify-between gap-3">
          <div>
            <p class="text-xs capitalize text-muted-foreground">{{ metric.channel }}</p>
            <h2 class="mt-2 text-sm font-semibold">{{ ui(metricLabel(metric.name)) }}</h2>
          </div>
          <StatusIndicator :status="metric.status" />
        </div>
        <p class="mt-6 font-editorial text-4xl">
          {{ metric.value === null ? '—' : formatNumber(metric.value) }}
        </p>
        <p class="mt-4 text-xs leading-6 text-muted-foreground">{{ metric.explanation }}</p>
        <p v-if="metric.observedAt" class="mt-3 text-[11px] text-muted-foreground">
          {{ ui('Observed:') }} {{ formatDate(metric.observedAt, { hour: '2-digit', minute: '2-digit' }) }}
        </p>
      </article>
    </div>
    <section v-else-if="!published.length" class="rounded-2xl border border-border bg-card px-8 py-14 text-center">
      <Icon :icon="BarChart3" :size="35" class="mx-auto text-primary" />
      <h2 class="mt-5 font-editorial text-2xl">{{ ui('Connect a channel for real results') }}</h2>
      <p class="mx-auto mt-4 max-w-lg text-sm leading-7 text-muted-foreground">
        {{
          ui(
            'Views and engagement data are not available yet. You can continue preparing and manually publishing posts.',
          )
        }}
      </p>
      <Button class="mt-6 min-h-11" @click="desk.navigate('/connections')"
        >{{ ui('View connection status') }} <Icon :icon="ArrowUpRight" :size="16" class="ml-2"
      /></Button>
    </section>
    <section :class="published.length ? 'rounded-2xl border border-border bg-card p-6' : 'query-region'">
      <h2 class="font-editorial text-2xl">{{ ui('Publishing history') }}</h2>
      <p v-if="uncovered" class="mt-2 text-xs text-warning">
        {{ ui('Taken from the latest {shown} of {total} plans.', uncovered) }}
      </p>
      <div v-if="published.length" class="mt-5 divide-y divide-border">
        <div v-for="item in published" :key="item.id" class="flex flex-wrap items-center justify-between gap-4 py-4">
          <div>
            <p class="text-sm font-semibold">
              {{ item.draftTitle ?? ui('Published post') }}
            </p>
            <p class="mt-2 text-xs text-muted-foreground">{{ item.channel }} · {{ formatDate(item.scheduledAt) }}</p>
            <p class="mt-2 break-all text-xs text-muted-foreground">{{ item.externalId }}</p>
          </div>
          <StatusIndicator :status="item.status" />
        </div>
      </div>
      <p v-else class="query-label">
        {{ ui('No channel delivery history yet. Planned posts are not included in this list.') }}
      </p>
    </section>
    <DataRegion
      v-if="published.length"
      :is-first-load="caches === null && !hasFailed"
      :is-refreshing="isLoading && caches !== null"
      :error="hasFailed ? { message: '' } : null"
      :has-data="caches !== null"
      :unavailable-title="ui('Saved results are unavailable right now.')"
      :loading-label="ui('Loading saved results…')"
      @retry="load"
    >
      <template #retry="{ retry }">
        <Button variant="outline" class="min-h-11" :is-loading="isLoading" @click="retry">{{ ui('Retry') }}</Button>
      </template>
      <template #skeleton>
        <div class="space-y-5" aria-hidden="true">
          <div
            v-for="card in Math.min(published.length, 3)"
            :key="card"
            class="h-72 animate-pulse rounded-2xl bg-muted"
          />
        </div>
      </template>
      <div ref="planList" class="space-y-5">
        <ObservedMetricsPanel
          v-for="(plan, index) in shownPlans"
          :key="plan.id"
          :plan="plan"
          :saved="caches?.get(plan.id)"
          v-bind="planLoader.itemAttrs(index)"
        />
      </div>
      <LoadMoreButton :loader="planLoader" />
    </DataRegion>
    <section class="grid gap-4 md:grid-cols-3">
      <article
        v-for="idea in [
          { title: 'A or B', note: 'Assess interest in colours or designs through comments and replies.' },
          { title: 'Product card', note: 'Track saves and questions about the product.' },
          { title: 'Process video', note: 'Track viewing duration and shares.' },
        ]"
        :key="idea.title"
        class="rounded-xl border border-dashed border-border p-5"
      >
        <h3 class="text-sm font-semibold">{{ ui(idea.title) }}</h3>
        <p class="mt-3 text-xs leading-6 text-muted-foreground">{{ ui(idea.note) }}</p>
        <span class="mt-4 inline-block text-[10px] uppercase tracking-wider text-primary">{{
          ui('For the next analysis')
        }}</span>
      </article>
    </section>
  </div>
</template>
