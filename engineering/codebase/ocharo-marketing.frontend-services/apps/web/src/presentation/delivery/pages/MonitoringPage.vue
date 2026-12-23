<script setup lang="ts">
import { computed, onMounted, onScopeDispose, ref, watch } from 'vue';
import { usePolling } from '@wod-sdk-beta/fe/foundation/net';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import { useErrorToast } from '@ocharomarketing/connect/Feedback';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { DeliveryExtensions, type OperationsOverviewModel } from '../../../domain/marketing';
import { OperationsExtensions as ops } from '../../../domain/marketing/OperationsExtensions';
import DeliveryPanel from '../DeliveryPanel.vue';
import { DeliveryStateDisplays } from '../DeliveryStateDisplays';
import DeliveryStateIndicator from '../DeliveryStateIndicator.vue';

/** @internal How often the saved state is read again (ms). */
const RefreshMs = 30_000;
/** @internal The name of each background worker. */
const WorkerNames: Readonly<Record<string, string>> = {
  automation: 'Catalogue and planning',
  publication: 'Delivery queue',
  generation: 'Image generation',
};
/** @internal What each worker status means. */
const WorkerStatuses: Readonly<Record<string, string>> = {
  unobserved: 'Not observed yet',
  healthy: 'Checks are running',
  running: 'Started',
  failed: 'The last check failed',
  stale: 'No new signal',
};
/** @internal The worker statuses that need a look. */
const WorkerWarnings: readonly string[] = ['failed', 'stale', 'unobserved'];

/** Renders where deliveries stopped, from saved records only. */
defineOptions({ name: 'MonitoringPage' });
const { t: ui, formatDate } = useUiLocale();
const desk = useMarketingWorkspace();
const overview = ref<OperationsOverviewModel | null>(null);
const refreshError = ref('');
const loading = ref(false);
useErrorToast(refreshError);
let reading = false;
const abort = new AbortController();
const counts = computed(() =>
  overview.value
    ? [
        { label: 'Approved, not planned', value: overview.value.approvedUnplanned },
        { label: 'Queued', value: overview.value.queued },
        { label: 'Sending', value: overview.value.running },
        { label: 'Failed', value: overview.value.failed },
        { label: 'Outcome unknown', value: overview.value.unknown },
        { label: 'Held', value: overview.value.held },
      ]
    : [],
);
/** The deliveries that need a look, each beside its plan when the desk lists it. */
const attention = computed(() =>
  (overview.value?.attentionDeliveries ?? []).map((item) => {
    const plan = desk.workspace.value?.schedules.find((schedule) => schedule.id === item.scheduleId);
    // The desk's own copy is newer once a command on this page settled the delivery.
    const operation = DeliveryExtensions.operationOf(desk.workspace.value, item.scheduleId) ?? item;
    return { operation, plan, state: DeliveryExtensions.stateOfOperation(operation) };
  }),
);

function date(value: string | null) {
  return value ? formatDate(value, { hour: '2-digit', minute: '2-digit' }) : ui('Not observed');
}

/** Reads the saved state; a provider is never asked and nothing is sent. */
async function load(quiet = false) {
  if (reading || abort.signal.aborted) return;
  reading = true;
  loading.value = !quiet;
  if (!quiet) refreshError.value = '';
  const result = await desk.getOperations(abort.signal);
  if (abort.signal.aborted) return;
  if (result.ok) {
    overview.value = result.value;
    refreshError.value = '';
  } else if (result.failure.code !== 'cancelled') refreshError.value = desk.failureMessage(result.failure);
  loading.value = false;
  reading = false;
}

/** Reads the counts again after a command changed the desk. */
watch(desk.workspace, () => load(true));
onMounted(() => load());
usePolling(() => load(true), { intervalMs: RefreshMs });
onScopeDispose(() => abort.abort());
</script>

<template>
  <div class="space-y-6">
    <header class="flex flex-wrap items-start justify-between gap-4">
      <div>
        <p class="text-xs uppercase tracking-widest text-primary">{{ ui('Monitoring') }}</p>
        <h1 class="mt-2 font-editorial text-3xl">{{ ui('Where did posts stop?') }}</h1>
        <p class="mt-3 max-w-2xl text-sm leading-6 text-muted-foreground">
          {{
            ui(
              'Local status refreshes every 30 seconds. Unapproved plans are not sent; deliveries with unknown outcomes are not retried automatically.',
            )
          }}
        </p>
      </div>
      <Button variant="outline" class="min-h-11" :is-disabled="loading" :is-loading="loading" @click="load()">{{
        ui('Refresh')
      }}</Button>
    </header>
    <div v-if="loading && !overview" aria-busy="true" class="query-region space-y-6">
      <div class="grid grid-cols-2 gap-3 xl:grid-cols-6">
        <article v-for="stat in 6" :key="stat" class="rounded-xl border border-border bg-card p-4" aria-hidden="true">
          <SkeletonState class="h-4 w-3/4" /><SkeletonState class="mt-3 h-9 w-16" />
        </article>
      </div>
      <div class="grid gap-4 md:grid-cols-3">
        <article
          v-for="worker in 3"
          :key="worker"
          class="rounded-xl border border-border bg-card p-5 space-y-3"
          aria-hidden="true"
        >
          <SkeletonState class="h-5 w-2/3" /><SkeletonState class="h-5 w-1/2" /><SkeletonState
            class="h-4 w-3/4"
          /><SkeletonState class="h-4 w-3/4" />
        </article>
      </div>
      <div class="rounded-xl border border-border bg-card p-5 space-y-4" aria-hidden="true">
        <SkeletonState class="h-8 w-64" /><SkeletonState class="h-5 w-3/4" /><SkeletonState class="h-10 w-full" />
      </div>
    </div>
    <p v-if="!loading && !overview" class="query-label" role="status">
      {{ ui('Content unavailable. Try refreshing.') }}
    </p>
    <div v-if="overview" :aria-busy="loading" class="space-y-6">
      <p class="text-xs text-muted-foreground">
        {{ ui('Saved state:') }} {{ date(overview.observedAt) }} · {{ overview.timeZone }}
      </p>
      <section class="grid grid-cols-2 gap-3 xl:grid-cols-6" :aria-label="ui('Counts')">
        <article v-for="count in counts" :key="count.label" class="rounded-xl border border-border bg-card p-4">
          <p class="text-xs text-muted-foreground">{{ ui(count.label) }}</p>
          <SkeletonState v-if="loading" class="mt-3 h-9 w-16" />
          <p v-else class="mt-3 font-editorial text-3xl">{{ count.value }}</p>
        </article>
      </section>
      <section class="grid gap-4 md:grid-cols-3" :aria-label="ui('Background workers')">
        <article
          v-for="worker in overview.workers"
          :key="worker.worker"
          class="rounded-xl border border-border bg-card p-5"
        >
          <h2 class="font-semibold">{{ ui(WorkerNames[worker.worker] ?? worker.worker) }}</h2>
          <p class="mt-3 text-sm" :class="WorkerWarnings.includes(worker.status) ? 'text-warning' : 'text-primary'">
            {{ ui(WorkerStatuses[worker.status] ?? worker.status) }}
          </p>
          <p class="mt-3 text-xs text-muted-foreground">{{ ui('Signal:') }} {{ date(worker.checkedAt) }}</p>
          <p class="mt-1 text-xs text-muted-foreground">
            {{ ui('Successful check:') }} {{ date(worker.lastSuccessAt) }}
          </p>
          <p v-if="worker.lastError" class="mt-3 break-words text-xs leading-6 text-warning">
            {{ ui('Reason:') }} {{ ui(worker.lastError) }}
          </p>
        </article>
      </section>
      <section class="rounded-xl border border-border bg-card p-5">
        <h2 class="font-editorial text-2xl">{{ ui('Delivery permissions') }}</h2>
        <p class="mt-3 text-sm">
          {{ ui('Live delivery:') }} {{ overview.delivery.publishingEnabled ? ui('on') : ui('off') }}
          {{ ui('· Read channel metrics:') }} {{ overview.delivery.metricReadsEnabled ? ui('on') : ui('off') }}
        </p>
        <p class="mt-3 text-xs leading-6 text-muted-foreground">
          {{
            ui(
              'A running queue service does not mean a channel is connected. Each delivery needs a reviewed post, destination and separate authorization.',
            )
          }}
        </p>
        <p class="mt-3 text-xs">
          {{ ui('Catalogue attempt:') }} {{ date(overview.automation.lastSyncAt) }} {{ ui('· Scheduling attempt:') }}
          {{ date(overview.automation.lastFillAt) }}
        </p>
        <p v-if="overview.automation.lastError" class="mt-3 break-words text-xs leading-6 text-warning">
          {{ ui('Last saved error, {time}:', { time: date(overview.automation.lastErrorAt) }) }}
          {{ ui(overview.automation.lastError) }}
        </p>
        <Button class="mt-4 min-h-11" variant="outline" size="sm" @click="desk.navigate('/connections')">{{
          ui('Check connections')
        }}</Button>
      </section>
      <section class="rounded-2xl border border-border bg-card p-5">
        <h2 class="font-editorial text-2xl">{{ ui('Deliveries needing attention') }}</h2>
        <p v-if="!attention.length" class="mt-4 text-sm text-muted-foreground">
          {{ ui('No failed, held, unknown or overdue authorized deliveries.') }}
        </p>
        <article
          v-for="{ operation, plan, state } in attention"
          :key="operation.scheduleId"
          class="mt-4 rounded-xl border border-border p-4"
        >
          <div class="flex flex-wrap items-center gap-3">
            <h3 class="text-sm font-semibold">
              {{ operation.snapshot.draft.title }} · {{ ops.channels[operation.provider] ?? operation.provider }}
            </h3>
            <DeliveryStateIndicator v-if="!plan" :state="state" />
          </div>
          <p class="mt-1 text-xs text-muted-foreground">
            {{ ui('Planned for {time} Tashkent', { time: date(operation.dueAt) }) }}
          </p>
          <DeliveryPanel v-if="plan" :plan="plan" />
          <p v-else class="mt-2 text-xs leading-6 text-warning">
            {{ ui(operation.message ?? DeliveryStateDisplays[state].description) }}
          </p>
          <Button
            variant="ghost"
            class="mt-3 min-h-11"
            @click="desk.navigate(`/calendar?plan=${encodeURIComponent(operation.scheduleId)}`)"
            >{{ ui('View in calendar') }}</Button
          >
        </article>
      </section>
      <section class="rounded-2xl border border-border bg-card p-5">
        <h2 class="font-editorial text-2xl">{{ ui('Overdue plans') }}</h2>
        <p class="mt-2 text-xs leading-6 text-muted-foreground">
          {{ ui('These plans are not authorized for delivery. Record manually published posts in Results.') }}
        </p>
        <p v-if="!overview.attentionPlans.length" class="mt-4 text-sm text-muted-foreground">
          {{ ui('No overdue plans.') }}
        </p>
        <article
          v-for="item in overview.attentionPlans"
          :key="item.id"
          class="mt-4 flex flex-wrap items-center justify-between gap-3 rounded-xl bg-muted p-4"
        >
          <div class="min-w-0">
            <p class="text-sm font-semibold">{{ item.draftTitle ?? ui('Saved post') }}</p>
            <p class="mt-1 text-xs">{{ ops.channels[item.channel] ?? item.channel }} · {{ date(item.scheduledAt) }}</p>
          </div>
          <Button
            variant="outline"
            class="min-h-11"
            @click="desk.navigate(`/calendar?plan=${encodeURIComponent(item.id)}`)"
            >{{ ui('View plan') }}</Button
          >
        </article>
      </section>
    </div>
  </div>
</template>
