<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue';
import { RefreshCw } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import { notifyError } from '@ocharomarketing/connect/Feedback';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../application/common';
import { MarketingExtensions, type MetricCacheModel, type ScheduleModel } from '../../domain/marketing';
import StatusIndicator from '../common/StatusIndicator.vue';
import { metricLabel } from './MetricLabels';

/** Defines props for the results of one published plan. */
interface ObservedMetricsPanelProps {
  readonly plan: ScheduleModel;
  /** The plan's saved metrics from the page's one read; without them the panel reads its own. */
  readonly saved?: MetricCacheModel;
}

/** @internal The outcome of a channel read that brought every metric. */
const CompleteRead = 'succeeded';

/** Renders one plan's saved metrics; the channel is read only when its button is pressed. */
defineOptions({ name: 'ObservedMetricsPanel' });
const props = defineProps<ObservedMetricsPanelProps>();
const { t: ui, formatNumber, formatDate } = useUiLocale();
const desk = useMarketingWorkspace();
/** What the panel read by itself, with the plan's whole history. */
const own = shallowRef<MetricCacheModel | null>(null);
const loading = ref(false);
const refreshing = ref(false);
let controller: AbortController | null = null;
let requestVersion = 0;
const cache = computed(() => own.value ?? props.saved ?? null);
const operation = computed(() =>
  desk.workspace.value?.publicationOperations?.find((item) => item.scheduleId === props.plan.id),
);
const connection = computed(() =>
  desk.workspace.value?.connections.find((item) => item.id === operation.value?.connectionId),
);
const canRefresh = computed(
  () =>
    desk.workspace.value?.deliverySettings?.metricReadsEnabled === true &&
    connection.value?.metricReadsEnabled === true &&
    connection.value.verificationStatus === 'verified' &&
    operation.value?.provider === 'x' &&
    connection.value.capabilities.includes('public-metrics') &&
    connection.value.accountId === operation.value.snapshot.identity.accountId &&
    connection.value.destinationId === operation.value.snapshot.identity.destinationId &&
    operation.value?.receipt !== null &&
    operation.value?.receipt !== undefined &&
    props.plan.status === 'published',
);
const observations = computed(() =>
  [...(cache.value?.observations ?? [])].sort((a, b) => (b.observedAt ?? '').localeCompare(a.observedAt ?? '')),
);
const history = computed(() =>
  [...(cache.value?.history ?? cache.value?.observations ?? [])].sort((a, b) =>
    (b.observedAt ?? '').localeCompare(a.observedAt ?? ''),
  ),
);
const latest = computed(() => {
  const seen = new Set<string>();
  return observations.value.filter((item) => {
    const key = JSON.stringify([item.provider, item.receiptId, item.name, item.scope, item.aggregation]);
    if (seen.has(key)) return false;
    seen.add(key);
    return true;
  });
});
// A new page read replaces what the panel read before it.
watch(
  () => props.saved,
  () => (own.value = null),
);
watch(
  () => props.plan.id,
  () => {
    own.value = null;
    if (!props.saved) void load();
  },
);
onMounted(() => {
  if (!props.saved) void load();
});
onBeforeUnmount(() => {
  requestVersion++;
  controller?.abort();
});

/** Reads the plan's saved metrics; the social provider is not contacted. */
async function load() {
  controller?.abort();
  controller = new AbortController();
  const version = ++requestVersion;
  loading.value = true;
  const result = await desk.getMetrics(props.plan.id, controller.signal);
  if (version !== requestVersion) return;
  if (result.ok) own.value = result.value;
  else notifyError(desk.failureMessage(result.failure));
  loading.value = false;
}

/** Reads the channel itself; a failed read keeps the earlier observations and is reported beside them. */
async function refresh() {
  if (!canRefresh.value || refreshing.value) return;
  const { id } = props.plan;
  refreshing.value = true;
  try {
    const result = await desk.refreshMetrics(id);
    if (result.ok && id === props.plan.id) own.value = result.value;
  } finally {
    refreshing.value = false;
  }
}
</script>
<template>
  <article class="rounded-2xl border border-border bg-card p-5 sm:p-6">
    <div class="flex flex-wrap items-start justify-between gap-4">
      <div>
        <h2 class="font-editorial text-2xl">
          {{ plan.draftTitle ?? operation?.snapshot.draft.title ?? ui('Published post') }}
        </h2>
        <p class="mt-2 text-xs text-muted-foreground">
          {{ plan.channel }} · {{ plan.draftRevision }}{{ ui(' revision ·') }}
          {{ formatDate(plan.scheduledAt, { hour: '2-digit', minute: '2-digit' }) }}
        </p>
      </div>
      <StatusIndicator :status="plan.status" />
    </div>
    <p v-if="operation?.receipt" class="mt-3 break-all text-[11px] text-muted-foreground">
      {{ ui('Confirmation:') }} {{ operation.receipt.externalId }} · {{ ui(operation.receipt.stage) }}
    </p>
    <div class="mt-5 flex flex-wrap items-center gap-3">
      <Button
        variant="outline"
        size="sm"
        class="min-h-11"
        :is-disabled="loading || refreshing"
        :is-loading="loading"
        @click="load"
        >{{ ui('Refresh') }}</Button
      >
      <RightsButton
        needs="edit"
        variant="outline"
        size="sm"
        class="min-h-11"
        :is-disabled="!canRefresh || refreshing || desk.busy.value !== null"
        :is-loading="refreshing"
        @click="refresh"
        ><Icon :icon="RefreshCw" :size="14" class="mr-2" />{{ ui('Refresh from channel') }}</RightsButton
      ><span class="text-[11px] leading-5 text-muted-foreground">{{
        plan.channel === 'x'
          ? ui('Reading X data may use credits. Data is read only when the button is pressed.')
          : ui('The channel is read only when this button is pressed.')
      }}</span>
    </div>
    <p v-if="!canRefresh" class="mt-3 text-xs leading-6 text-muted-foreground">
      {{
        ui(
          'Requires a confirmed publication, a verified connection and permission to read metrics. Only saved observations appear below.',
        )
      }}
    </p>
    <div v-if="loading && !cache" aria-busy="true" class="mt-5 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
      <div v-for="card in 3" :key="card" class="h-40 animate-pulse rounded-xl bg-muted" aria-hidden="true" />
    </div>
    <div v-if="cache?.lastAttempt" class="mt-4 rounded-lg bg-muted p-3 text-xs leading-6">
      <p>
        {{ ui('Last request:') }}
        {{ formatDate(cache.lastAttempt.attemptedAt, { hour: '2-digit', minute: '2-digit' }) }} ·
        {{ ui(MarketingExtensions.statusLabel(cache.lastAttempt.status)) }}
      </p>
      <p v-if="cache.lastAttempt.status !== CompleteRead" class="text-muted-foreground">
        {{ ui('Needs attention') }}
      </p>
    </div>
    <div v-if="latest.length" :aria-busy="loading" class="mt-5 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
      <div v-for="item in latest" :key="item.id" class="rounded-xl border border-border p-4">
        <p class="text-xs font-semibold">{{ ui(metricLabel(item.name)) }}</p>
        <SkeletonState v-if="loading" class="mt-3 h-9 w-20" />
        <p v-else class="mt-3 font-editorial text-3xl">
          {{ item.value === null ? '—' : formatNumber(item.value) }}
        </p>
        <p class="mt-3 text-[11px] leading-5 text-muted-foreground">
          {{ item.scope === 'post' ? ui('Post') : ui('Account') }} ·
          {{ item.aggregation === 'cumulative' ? ui('Cumulative') : item.aggregation }} ·
          {{ ui(MarketingExtensions.statusLabel(item.availability)) }}
        </p>
        <p v-if="item.observedAt" class="mt-2 text-[11px] text-muted-foreground">
          {{ ui('Observed:') }} {{ formatDate(item.observedAt, { hour: '2-digit', minute: '2-digit' }) }}
        </p>
        <p v-if="item.reason" class="mt-2 text-xs leading-6 text-muted-foreground">{{ ui(item.reason) }}</p>
      </div>
    </div>
    <p v-else-if="cache" class="query-label">
      {{ ui('No saved observations. This does not mean zero results.') }}
    </p>
    <p v-if="!loading && !cache" class="query-label" role="status">
      {{ ui('Content unavailable. Try refreshing.') }}
    </p>
    <details v-if="history.length" class="mt-2 text-xs">
      <summary class="cursor-pointer py-3.5 font-semibold text-primary">
        {{ cache?.history ? ui('Observation history') : ui('Saved observations') }} · {{ history.length }}
      </summary>
      <div v-if="cache?.historyTruncated" class="mt-3 flex flex-wrap items-center gap-3">
        <p class="text-[11px] leading-6 text-muted-foreground">
          {{ ui('Showing the latest {count} observations; earlier history is preserved.', { count: history.length }) }}
        </p>
        <Button v-if="!own" variant="outline" size="sm" class="min-h-11" :is-loading="loading" @click="load">{{
          ui('Read more history')
        }}</Button>
      </div>
      <div class="mt-3 space-y-3">
        <div v-for="item in history" :key="item.id" class="rounded-lg bg-muted/40 p-3">
          <p>
            {{ ui(metricLabel(item.name)) }}: {{ item.value === null ? ui('No data') : formatNumber(item.value) }} ·
            {{ ui(item.scope) }} ·
            {{ ui(item.aggregation) }}
          </p>
          <p class="mt-1 break-all text-[11px] leading-6 text-muted-foreground">
            {{ item.provider }} {{ ui('· Confirmation') }} {{ item.receiptId }} ·
            {{
              item.observedAt
                ? formatDate(item.observedAt, { hour: '2-digit', minute: '2-digit' })
                : ui('No observation date')
            }}
          </p>
        </div>
      </div>
    </details>
  </article>
</template>
