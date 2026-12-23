<script setup lang="ts">
import { computed, nextTick, onMounted, ref, useTemplateRef } from 'vue';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import { TextAreaInput, TextInput, UrlInput } from '@wod-sdk-beta/fe/presentation/forms';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../application/common';
import { useManualEngagement, type EngagementMetric } from '../../application/results';
import type { EngagementObservationModel } from '../../domain/marketing';
import { OperationsExtensions as ops } from '../../domain/marketing/OperationsExtensions';

/** @internal One day (ms). */
const DayMs = 86_400_000;

/** Renders the results operators recorded by hand, and the form that records one. */
defineOptions({ name: 'ManualEngagementPanel' });
const { t: ui, formatDate, formatNumber } = useUiLocale();
const desk = useMarketingWorkspace();
const {
  overview,
  isLoading: loading,
  isSaving: saving,
  isOpen,
  form,
  isDirty: dirty,
  load,
  begin,
  close,
  save,
} = useManualEngagement();
const entry = useTemplateRef<HTMLFormElement>('entry');
const channel = ref('all');
const period = ref('30');
const filtered = computed(() =>
  (overview.value?.observations ?? []).filter(
    (item) =>
      (channel.value === 'all' || item.observation.channel === channel.value) &&
      (period.value === 'all' || Date.parse(item.observation.observedAt) >= Date.now() - Number(period.value) * DayMs),
  ),
);
const latest = computed(() => ops.latest(filtered.value));
const eligibleSchedules = computed(() =>
  (desk.workspace.value?.schedules ?? []).filter((s) => s.channel === form.channel),
);
onMounted(load);

/** Opens the form and brings it on screen: its cards can sit far below it. */
async function open(item?: EngagementObservationModel) {
  begin(item);
  await nextTick();
  entry.value?.scrollIntoView?.({ block: 'start' });
  entry.value?.querySelector<HTMLElement>('input')?.focus({ preventScroll: true });
}

function date(value: string) {
  return formatDate(value, { hour: '2-digit', minute: '2-digit' });
}

/** Formats a count; an unknown one is a dash, never zero. */
function count(value: number | null): string {
  return value === null ? '—' : formatNumber(value);
}

/** Resolves how a count changed since the post's previous observation, `null` when either is unknown. */
function delta(item: EngagementObservationModel, key: EngagementMetric) {
  const old = ops.previous(item, overview.value?.observations ?? [])?.observation[key];
  const current = item.observation[key];
  if (old === null || old === undefined || current === null) return null;
  const difference = current - old;
  return `${difference >= 0 ? '+' : ''}${formatNumber(difference)}`;
}
</script>
<template>
  <section class="space-y-5" aria-labelledby="manual-engagement-heading">
    <div class="flex flex-wrap items-start justify-between gap-4">
      <div>
        <h2 id="manual-engagement-heading" class="font-editorial text-2xl">{{ ui('Manually observed results') }}</h2>
        <p class="mt-2 max-w-3xl text-xs leading-6 text-muted-foreground">
          {{
            ui(
              'Enter Instagram, Telegram or website post results with the date and source. These are operator records, not channel API confirmations.',
            )
          }}
        </p>
      </div>
      <div class="flex flex-wrap gap-3">
        <Button variant="outline" class="min-h-11" :is-disabled="saving" :is-loading="loading" @click="load()">{{
          ui('Refresh')
        }}</Button>
        <RightsButton needs="edit" class="min-h-11" :is-disabled="dirty || saving" @click="open()">{{
          ui('Add observation')
        }}</RightsButton>
      </div>
    </div>

    <form
      v-if="isOpen"
      ref="entry"
      class="space-y-4 rounded-xl border border-border bg-background p-4"
      @submit.prevent="save"
    >
      <h3 class="font-semibold">{{ ui('Cumulative post metrics') }}</h3>
      <fieldset :disabled="saving" class="space-y-4">
        <div class="grid gap-4 sm:grid-cols-2">
          <label class="block text-xs font-semibold"
            >{{ ui('Channel')
            }}<MarketingSelect
              v-model="form.channel"
              class="mt-1 min-h-11 w-full"
              :label="ui('Channel')"
              :options="Object.entries(ops.channels).map(([value, label]) => ({ value, label: ui(label) }))"
              :disabled="saving"
              @update:model-value="form.scheduleId = ''"
          /></label>
          <label class="block text-xs font-semibold"
            >{{ ui('Existing plan (optional)')
            }}<MarketingSelect
              v-model="form.scheduleId"
              class="mt-1 min-h-11 w-full"
              :label="ui('Existing plan (optional)')"
              :options="[
                { value: '' as const, label: ui('Not linked to a plan') },
                ...eligibleSchedules.map((plan) => ({ value: plan.id, label: plan.draftTitle || plan.id })),
              ]"
              :disabled="saving"
          /></label>
        </div>
        <label class="block text-xs font-semibold"
          >{{ ui('Post name') }}<TextInput v-model="form.title" is-required :maxlength="160" class="mt-1 min-h-11"
        /></label>
        <label class="block text-xs font-semibold"
          >{{ ui('Published post URL')
          }}<UrlInput
            v-model="form.postUrl"
            pattern="https://.*"
            is-required
            :maxlength="500"
            placeholder="https://"
            class="mt-1 min-h-11"
        /></label>
        <div class="grid gap-4 sm:grid-cols-2">
          <label class="block text-xs font-semibold"
            >{{ ui('Published at · Tashkent')
            }}<input
              v-model="form.publishedAt"
              type="datetime-local"
              required
              class="mt-1 min-h-11 w-full min-w-0 rounded-lg border border-border bg-card p-2"
          /></label>
          <label class="block text-xs font-semibold"
            >{{ ui('Observed at · Tashkent')
            }}<input
              v-model="form.observedAt"
              type="datetime-local"
              required
              class="mt-1 min-h-11 w-full min-w-0 rounded-lg border border-border bg-card p-2"
          /></label>
        </div>
        <p class="text-xs leading-6 text-muted-foreground">
          {{
            ui(
              'Leave unknown values blank. Enter 0 only for a real zero. Enquiries and orders are linked only as verified by you.',
            )
          }}
        </p>
        <div class="grid grid-cols-2 gap-3 sm:grid-cols-3">
          <label v-for="metric in ops.metrics" :key="metric.key" class="block text-xs font-semibold"
            >{{ ui(metric.label)
            }}<input
              v-model="form[metric.key]"
              type="number"
              min="0"
              max="1000000000"
              step="1"
              :placeholder="ui('Unknown')"
              class="mt-1 min-h-11 w-full rounded-lg border border-border bg-card p-2"
          /></label>
        </div>
        <label class="block text-xs font-semibold"
          >{{ ui('Source / evidence note')
          }}<TextAreaInput
            v-model="form.evidenceNote"
            :rows="2"
            is-required
            :maxlength="1000"
            :placeholder="ui('For example: Instagram Insights, reach for this post, read after 24 hours.')"
            class="mt-1"
          />
        </label>
      </fieldset>
      <div class="flex flex-wrap gap-3">
        <RightsButton needs="edit" type="submit" class="min-h-11" :is-loading="saving" :is-disabled="saving">{{
          ui('Save observation')
        }}</RightsButton
        ><Button type="button" variant="ghost" class="min-h-11" :is-disabled="saving" @click="close">{{
          ui('Discard changes')
        }}</Button>
      </div>
      <p class="text-xs leading-5 text-muted-foreground">
        {{ ui('The record enters immutable history. To correct an error, add a new observation later.') }}
      </p>
    </form>
    <div class="flex flex-wrap gap-3">
      <label class="text-xs font-semibold"
        >{{ ui('Channel')
        }}<MarketingSelect
          v-model="channel"
          class="mt-1 min-h-11"
          :label="ui('Channel')"
          :options="[
            { value: 'all' as const, label: ui('All') },
            ...Object.entries(ops.channels).map(([value, label]) => ({ value, label: ui(label) })),
          ]"
      /></label>
      <label class="text-xs font-semibold"
        >{{ ui('Observation period')
        }}<MarketingSelect
          v-model="period"
          class="mt-1 min-h-11"
          :label="ui('Observation period')"
          :options="[
            { value: '7' as const, label: ui('7 days') },
            { value: '30' as const, label: ui('30 days') },
            { value: '90' as const, label: ui('90 days') },
            { value: 'all' as const, label: ui('All saved') },
          ]"
      /></label>
    </div>
    <p class="text-xs leading-6 text-muted-foreground">
      {{
        ui(
          'Shows each post’s latest observation without adding repeated cumulative counts. Engagement = (likes + comments + shares + saves) ÷ reach × 100. No percentage is calculated when any value is unknown.',
        )
      }}
    </p>
    <p v-if="overview && overview.observationCount > overview.observations.length" class="text-xs text-warning">
      {{
        ui('Showing the latest {shown} of {total} records. Weekly totals use the full history.', {
          shown: formatNumber(overview.observations.length),
          total: formatNumber(overview.observationCount),
        })
      }}
    </p>
    <div v-if="loading && !overview" class="query-region grid gap-4 xl:grid-cols-2" aria-busy="true">
      <article v-for="card in 2" :key="card" class="space-y-4 rounded-xl border border-border p-4" aria-hidden="true">
        <SkeletonState class="h-4 w-24" /><SkeletonState class="h-6 w-1/2" /><SkeletonState class="h-4 w-40" />
        <div class="grid grid-cols-3 gap-3">
          <div v-for="metric in ops.metrics" :key="metric.key" class="space-y-2">
            <SkeletonState class="h-3 w-16" /><SkeletonState class="h-5 w-12" />
          </div>
        </div>
        <SkeletonState class="h-5 w-full" /><SkeletonState class="h-9 w-40" />
      </article>
    </div>
    <div v-else-if="!overview" class="text-center">
      <p class="query-label">{{ ui('Manual observations unavailable') }}</p>
      <Button variant="outline" class="min-h-11" @click="load()">{{ ui('Retry') }}</Button>
    </div>
    <p v-else-if="!latest.length" class="query-label">
      {{ ui('No manual observations for this period. Missing data is not counted as zero.') }}
    </p>
    <div class="grid gap-4 xl:grid-cols-2" :aria-busy="loading">
      <article v-for="item in latest" :key="item.observation.id" class="min-w-0 rounded-xl border border-border p-4">
        <div class="flex flex-wrap items-start justify-between gap-3">
          <div>
            <p class="text-[11px] text-muted-foreground">
              {{ ops.channels[item.observation.channel] }} {{ ui('· Manual') }}
            </p>
            <h3 class="mt-1 font-semibold">{{ item.observation.title }}</h3>
          </div>
          <SkeletonState v-if="loading" class="h-7 w-16" /><strong v-else class="text-xl">{{
            item.engagementRate === null ? '—' : `${item.engagementRate}%`
          }}</strong>
        </div>
        <a
          :href="item.observation.postUrl"
          target="_blank"
          rel="noopener noreferrer"
          class="block break-all py-3.5 text-xs text-primary"
          >{{ ui('Open post') }}</a
        >
        <p class="text-xs text-muted-foreground">
          {{ ui('Observed:') }} {{ date(item.observation.observedAt) }} {{ ui('· Published:') }}
          {{ date(item.observation.publishedAt) }}
        </p>
        <div class="mt-4 grid grid-cols-3 gap-3">
          <div v-for="metric in ops.metrics" :key="metric.key">
            <p class="text-[10px] text-muted-foreground">{{ ui(metric.label) }}</p>
            <SkeletonState v-if="loading" class="mt-1 h-5 w-12" />
            <p v-else class="mt-1 text-sm font-semibold">
              {{ count(item.observation[metric.key]) }}
              <span v-if="delta(item, metric.key) !== null" class="font-normal text-[10px] text-muted-foreground"
                >({{ delta(item, metric.key) }})</span
              >
            </p>
          </div>
        </div>
        <p class="mt-3 text-xs leading-6">{{ item.observation.evidenceNote }}</p>
        <p v-if="ops.previous(item, overview?.observations ?? [])" class="mt-2 text-[10px] text-muted-foreground">
          {{
            ui(
              'The difference in brackets compares the previous manual observation of the same URL. Channel API counts are not added.',
            )
          }}
        </p>
        <RightsButton
          needs="edit"
          size="sm"
          variant="outline"
          class="mt-4 min-h-11"
          :is-disabled="dirty || saving"
          @click="open(item)"
          >{{ ui('Add a new measurement') }}</RightsButton
        >
        <details class="text-xs">
          <summary class="cursor-pointer py-3.5 text-primary">{{ ui('Observation history for this post') }}</summary>
          <div
            v-for="past in overview?.observations.filter(
              (x) =>
                x.observation.channel === item.observation.channel &&
                x.observation.postUrl === item.observation.postUrl,
            )"
            :key="past.observation.id"
            class="mt-3 rounded-lg bg-muted p-3"
          >
            <p>
              {{ date(past.observation.observedAt) }} {{ ui('· Reach') }} {{ count(past.observation.reach) }} ·
              {{ past.engagementRate === null ? ui('Engagement unknown') : `${past.engagementRate}%` }}
            </p>
            <p class="mt-1 text-muted-foreground">{{ past.observation.evidenceNote }}</p>
          </div>
        </details>
      </article>
    </div>
    <UnsavedChangesGuard :is-dirty="dirty || saving" />
  </section>
</template>
