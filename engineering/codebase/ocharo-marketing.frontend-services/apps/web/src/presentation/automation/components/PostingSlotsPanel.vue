<script setup lang="ts">
import { computed, ref, useId } from 'vue';
import { CalendarClock, Plus, Trash2, Zap } from 'lucide-vue-next';
import { toggleItem } from '@wod-sdk-beta/fe/foundation/collections';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeaderCell,
  TableRow,
} from '@wod-sdk-beta/fe/presentation/display';
import { CheckboxInput } from '@wod-sdk-beta/fe/presentation/forms';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { useUpcomingPlans } from '../../../application/deliveries';
import {
  ChannelType,
  ChannelTypeLabels,
  DeliveryExtensions,
  SlotChannels,
  type AutomationSettingsModel,
  type DraftModel,
  type PostingSlotModel,
  type ScheduleModel,
  type SlotFillReportModel,
} from '../../../domain/marketing';
import { OperationsExtensions } from '../../../domain/marketing/OperationsExtensions';
import DeliveryStateIndicator from '../../delivery/DeliveryStateIndicator.vue';
import { SettingsApproversOnly } from '../SettingsApproversOnly';

/** Defines props for the posting rhythm. */
interface PostingSlotsPanelProps {
  /** Whether the settings on screen are not saved yet; a fill reads only saved slots. */
  readonly isDirty: boolean;
}

/** @internal The weekdays as the API counts them, 1 being Monday. */
const Weekdays = [
  { value: 1, label: 'Mon', name: 'Monday' },
  { value: 2, label: 'Tue', name: 'Tuesday' },
  { value: 3, label: 'Wed', name: 'Wednesday' },
  { value: 4, label: 'Thu', name: 'Thursday' },
  { value: 5, label: 'Fri', name: 'Friday' },
  { value: 6, label: 'Sat', name: 'Saturday' },
  { value: 7, label: 'Sun', name: 'Sunday' },
] as const;
/** @internal The channels a slot can fill, as picker options. */
const SlotOptions = SlotChannels.map((channel) => ({ value: channel as string, label: ChannelTypeLabels[channel] }));
/** @internal The English source of who may plan posts. */
const ApproversOnly = 'Only people with approval access can plan posts.';
/** @internal How many coming plans the panel lists. */
const MaximumUpcoming = 12;

/** Renders the weekly posting slots and the plans they produced. */
defineOptions({ name: 'PostingSlotsPanel' });
const props = defineProps<PostingSlotsPanelProps>();
const form = defineModel<AutomationSettingsModel>('form', { required: true });
const { t, formatDate } = useUiLocale();
const desk = useMarketingWorkspace();
const { approvalRefusal } = useRights(SettingsApproversOnly);
const daysId = useId();
/** How many days ahead a fill plans. */
const days = ref(14);
const report = ref<SlotFillReportModel | null>(null);
/** How many approved posts have no live plan, in words; the desk's cut lists cannot count them. */
const waiting = computed(() => {
  const workspace = desk.workspace.value;
  if (!workspace) return '';
  if (workspace.coverage.draftsUpdatedAfter || workspace.coverage.schedulesAfter)
    return t('Monitoring counts the approved posts without a plan.');
  const planned = new Set(
    workspace.schedules.filter((plan) => plan.status !== 'cancelled').map((plan) => plan.draftId),
  );
  const isWaiting = ({ id, revision, approvedRevision }: DraftModel) =>
    approvedRevision === revision && !planned.has(id);
  return t('Approved posts without a plan: {count}.', { count: workspace.drafts.filter(isWaiting).length });
});
const { upcoming: nextPlans } = useUpcomingPlans(MaximumUpcoming);
const upcoming = computed(() =>
  nextPlans.value.map((plan) => ({
    plan,
    state: DeliveryExtensions.stateOf(plan, DeliveryExtensions.operationOf(desk.workspace.value, plan.id), Date.now()),
  })),
);

function time(instant: string): string {
  return formatDate(instant, { weekday: 'short', hour: '2-digit', minute: '2-digit' });
}

function channelName(plan: ScheduleModel): string {
  return OperationsExtensions.channels[plan.channel] ?? plan.channel;
}

function toggleDay(slot: PostingSlotModel, day: number): void {
  slot.days = toggleItem(slot.days, day).sort((a, b) => a - b);
}

function add(): void {
  form.value.slots.push({ id: '', channel: ChannelType.Telegram, days: [1, 3, 5], time: '19:00', enabled: true });
}

/** Turns approved posts into plans; nothing is sent. */
async function fill() {
  const result = await desk.fillSlots(days.value);
  if (!result.ok) return;
  report.value = result.value;
  desk.notice.value = t('Plans created: {count}. Each delivery still needs its own authorization.', {
    count: result.value.planned.length,
  });
}
</script>

<template>
  <section class="rounded-2xl border border-border bg-card p-6" aria-labelledby="slots-heading">
    <div class="flex flex-wrap items-center justify-between gap-4">
      <div class="min-w-0 flex-1 basis-60">
        <h2 id="slots-heading" class="flex items-center gap-2 font-editorial text-2xl">
          <Icon :icon="CalendarClock" :size="18" />{{ t('Publishing schedule') }}
        </h2>
        <p class="mt-1 text-sm text-muted-foreground">{{ t('Tashkent time.') }} {{ waiting }}</p>
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <label :for="daysId" class="text-xs">{{ t('Days ahead') }}</label>
        <input
          :id="daysId"
          v-model.number="days"
          type="number"
          inputmode="numeric"
          min="1"
          max="60"
          class="min-h-11 w-16 rounded-lg border border-border bg-background px-2 py-1.5 text-sm"
        />
        <RightsButton
          needs="approve"
          :approvers-only="ApproversOnly"
          class="min-h-11"
          :is-disabled="props.isDirty || desk.busy.value !== null"
          :is-loading="desk.busy.value === 'fill'"
          @click="fill"
          ><Icon :icon="Zap" :size="15" class="mr-2" />{{ t('Fill available slots') }}</RightsButton
        >
      </div>
    </div>
    <p v-if="props.isDirty" class="mt-2 text-xs text-warning">
      {{ t('Save your changes first: a fill uses the saved slots.') }}
    </p>
    <fieldset :disabled="approvalRefusal !== null">
      <Table v-if="form.slots.length" is-bare class="mt-4">
        <TableHead>
          <TableRow>
            <TableHeaderCell>{{ t('Channel') }}</TableHeaderCell>
            <TableHeaderCell>{{ t('Days') }}</TableHeaderCell>
            <TableHeaderCell>{{ t('Time') }}</TableHeaderCell>
            <TableHeaderCell>{{ t('Active') }}</TableHeaderCell>
            <TableHeaderCell
              ><span class="sr-only">{{ t('Delete') }}</span></TableHeaderCell
            >
          </TableRow>
        </TableHead>
        <TableBody>
          <TableRow v-for="(slot, index) in form.slots" :key="slot.id || `new-${index}`">
            <TableCell>
              <MarketingSelect
                v-model="slot.channel"
                class="min-h-11 lg:min-h-0"
                :label="t('Channel')"
                :options="SlotOptions"
                :disabled="desk.busy.value !== null"
              />
            </TableCell>
            <TableCell>
              <div role="group" :aria-label="t('Days')" class="flex flex-wrap gap-1">
                <button
                  v-for="day in Weekdays"
                  :key="day.value"
                  type="button"
                  :class="[
                    'min-h-11 min-w-11 rounded-md px-2 text-xs lg:min-h-8 lg:min-w-0',
                    slot.days.includes(day.value) ? 'bg-primary text-primary-foreground' : 'bg-muted text-foreground',
                  ]"
                  :aria-label="t(day.name)"
                  :aria-pressed="slot.days.includes(day.value)"
                  @click="toggleDay(slot, day.value)"
                >
                  {{ t(day.label) }}
                </button>
              </div>
              <p v-if="!slot.days.length" class="mt-1 text-xs text-warning">{{ t('Choose at least one day.') }}</p>
            </TableCell>
            <TableCell>
              <input
                v-model="slot.time"
                type="time"
                class="min-h-11 rounded-lg border border-border bg-background px-2 py-1.5 lg:min-h-9"
                :aria-label="t('Time')"
              />
            </TableCell>
            <TableCell>
              <label class="inline-flex min-h-11 min-w-11 items-center justify-center lg:min-h-8 lg:min-w-8"
                ><CheckboxInput v-model="slot.enabled" /><span class="sr-only">{{ t('Active') }}</span></label
              >
            </TableCell>
            <TableCell label="">
              <button
                type="button"
                class="inline-flex size-11 items-center justify-center rounded text-muted-foreground hover:text-destructive lg:size-8"
                :aria-label="t('Delete slot')"
                @click="form.slots.splice(index, 1)"
              >
                <Icon :icon="Trash2" :size="16" />
              </button>
            </TableCell>
          </TableRow>
        </TableBody>
      </Table>
      <p v-else class="mt-4 text-sm text-muted-foreground">
        {{ t('No slots yet. Approved posts are planned only by hand.') }}
      </p>
      <Button variant="ghost" class="mt-3 min-h-11" @click="add">
        <Icon :icon="Plus" :size="14" class="mr-1" />{{ t('Add a slot') }}
      </Button>
    </fieldset>
    <div v-if="report" class="mt-4 rounded-xl bg-muted p-4 text-sm">
      <p class="font-semibold">{{ t('New plans: {count}', { count: report.planned.length }) }}</p>
      <ul class="mt-2 space-y-1 text-xs">
        <li v-for="plan in report.planned" :key="plan.id">
          {{ time(plan.scheduledAt) }} · {{ channelName(plan) }} · {{ plan.draftTitle }}
        </li>
      </ul>
      <ul v-if="report.skipped.length" class="mt-2 list-disc pl-5 text-xs text-muted-foreground">
        <li v-for="reason in report.skipped" :key="reason">{{ t(reason) }}</li>
      </ul>
    </div>
    <div v-if="upcoming.length" class="mt-4">
      <h3 class="text-xs font-semibold uppercase tracking-wider text-muted-foreground">{{ t('Upcoming plans') }}</h3>
      <ul class="mt-2 grid gap-2 sm:grid-cols-2 xl:grid-cols-3">
        <li
          v-for="{ plan, state } in upcoming"
          :key="plan.id"
          class="flex min-w-0 items-start justify-between gap-2 rounded-lg border border-border px-3 py-2 text-xs"
        >
          <div class="min-w-0">
            <p class="font-semibold">{{ time(plan.scheduledAt) }} · {{ channelName(plan) }}</p>
            <p class="truncate text-muted-foreground">{{ plan.draftTitle ?? plan.draftId }}</p>
          </div>
          <DeliveryStateIndicator :state="state" />
        </li>
      </ul>
    </div>
  </section>
</template>
