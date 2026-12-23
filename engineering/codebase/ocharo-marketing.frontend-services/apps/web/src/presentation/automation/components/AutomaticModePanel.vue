<script setup lang="ts">
import { Zap } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { AutomationRunModel, AutomationSettingsModel } from '../../../domain/marketing';
import { SettingsApproversOnly } from '../SettingsApproversOnly';

/** Defines props for the unattended passes. */
interface AutomaticModePanelProps {
  /** The last passes, `null` until they were read. */
  readonly run: AutomationRunModel | null;
  readonly hasRunFailed: boolean;
}

/** Renders how often the server works by itself, and how its last pass went. */
defineOptions({ name: 'AutomaticModePanel' });
const props = defineProps<AutomaticModePanelProps>();
const form = defineModel<AutomationSettingsModel>('form', { required: true });
const emit = defineEmits<{ retry: [] }>();
const { t, formatDate } = useUiLocale();
const { approvalRefusal } = useRights(SettingsApproversOnly);

function time(instant: string | null): string {
  return formatDate(instant, { weekday: 'short', hour: '2-digit', minute: '2-digit' });
}
</script>

<template>
  <section class="rounded-2xl border border-border bg-card p-6" aria-labelledby="unattended-heading">
    <h2 id="unattended-heading" class="flex items-center gap-2 font-editorial text-2xl">
      <Icon :icon="Zap" :size="18" />{{ t('Automatic mode') }}
    </h2>
    <p class="mt-1 text-sm text-muted-foreground">
      {{
        t(
          'The server checks every 5 minutes. It refreshes the catalogue and schedules approved posts into available slots; it does not send anything automatically.',
        )
      }}
    </p>
    <fieldset :disabled="approvalRefusal !== null" class="mt-4 grid gap-4 text-sm sm:grid-cols-2 lg:max-w-2xl">
      <label class="block text-xs font-semibold"
        >{{ t('Catalogue refresh interval in hours (0 — off)') }}
        <input
          v-model.number="form.autoSyncHours"
          type="number"
          inputmode="numeric"
          min="0"
          max="168"
          class="mt-1 block min-h-11 w-28 rounded-lg border border-border bg-background px-3 py-2 text-sm"
        />
      </label>
      <label class="block text-xs font-semibold"
        >{{ t('Days to schedule ahead (0 — off)') }}
        <input
          v-model.number="form.autoFillDays"
          type="number"
          inputmode="numeric"
          min="0"
          max="60"
          class="mt-1 block min-h-11 w-28 rounded-lg border border-border bg-background px-3 py-2 text-sm"
        />
      </label>
    </fieldset>
    <div v-if="props.run" class="mt-3 space-y-1 text-xs text-muted-foreground">
      <p>
        {{
          t('Last catalogue refresh: {refresh} · Last scheduling: {fill}', {
            refresh: time(props.run.lastSyncAt),
            fill: time(props.run.lastFillAt),
          })
        }}
        <template v-if="props.run.lastFillAt">{{
          t('({count} planned)', { count: props.run.lastFillPlanned })
        }}</template>
      </p>
      <p v-if="props.run.pendingDraftProductIds?.length">
        {{ t('New products waiting for their draft: {count}', { count: props.run.pendingDraftProductIds.length }) }}
      </p>
      <p v-if="props.run.lastError" class="break-words leading-6 text-warning">
        {{ t('Last error, {time}:', { time: time(props.run.lastErrorAt) }) }} {{ t(props.run.lastError) }}
      </p>
    </div>
    <p v-else-if="props.hasRunFailed" role="status" class="mt-3 flex flex-wrap items-center gap-2 text-xs">
      {{ t('The last automatic passes could not be read.') }}
      <Button size="sm" variant="outline" class="min-h-11 lg:min-h-0" @click="emit('retry')">{{ t('Retry') }}</Button>
    </p>
  </section>
</template>
