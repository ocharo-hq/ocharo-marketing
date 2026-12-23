<script setup lang="ts">
import { computed, nextTick, ref, shallowRef, useTemplateRef, watch } from 'vue';
import { useRoute } from 'vue-router';
import { CalendarClock, CalendarDays, ChevronDown, ChevronLeft, ChevronRight, Plus, X } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { Alert } from '@wod-sdk-beta/fe/presentation/feedback';
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { useHeldPlan, useLinkedPlan, useNow, usePlanActs, usePlanWeek } from '../../../application/deliveries';
import { DeliveryExtensions, DeliveryState, type ScheduleModel } from '../../../domain/marketing';
import { OperationsExtensions } from '../../../domain/marketing/OperationsExtensions';
import MovePlanModal from '../../posts/components/MovePlanModal.vue';
import DeliveryPanel from '../DeliveryPanel.vue';
import { DeliveryStateDisplays, UnheardDescription } from '../DeliveryStateDisplays';
import DeliveryStateIndicator from '../DeliveryStateIndicator.vue';

/** @internal The states that wait for an operator's decision. */
const AttentionStates: readonly DeliveryState[] = [
  DeliveryState.Held,
  DeliveryState.ConfirmedNotSent,
  DeliveryState.Unknown,
];

/** @internal The English source of who may change a plan. */
const ApproversOnly = 'Only people with approval access can move or cancel a plan.';

/** Renders the plans of one week with what happened to each. */
defineOptions({ name: 'CalendarPage' });
const { t: ui, formatDate } = useUiLocale();
const desk = useMarketingWorkspace();
const workspace = desk.workspace;
const route = useRoute();
const now = useNow();
const { approvalRefusal } = useRights(ApproversOnly);
const { cancel: cancelPlan } = usePlanActs();
/** Each queued plan's delivery, by its plan. */
const operations = computed(
  () => new Map(workspace.value?.publicationOperations?.map((item) => [item.scheduleId, item] as const)),
);
/** The plan the address names, and its read when the desk does not list it. */
const link = useLinkedPlan(typeof route.query.plan === 'string' ? route.query.plan : null);
const week = usePlanWeek(() => now.value);
const { today, offset, days, plans, weekPlans, isReading, hasFailed, retry } = week;
/** The week's plans, and the one being authorized wherever a colleague moved it. */
const { plans: agendaPlans, hold } = useHeldPlan(
  () => weekPlans.value,
  () => plans.value,
);
/** The plans whose delivery is open. */
const opened = ref(new Set<string>());
/** The plan whose new time is being chosen. */
const moving = shallowRef<ScheduleModel | null>(null);
const confirm = useTemplateRef<InstanceType<typeof ConfirmModal>>('confirm');
const agenda = useTemplateRef<HTMLElement>('agenda');
/** How many deliveries outside the shown week wait for a decision. */
const elsewhere = computed(() => {
  const shown = new Set(weekPlans.value.map((item) => item.id));
  return plans.value.filter((item) => !shown.has(item.id) && AttentionStates.includes(stateOf(item))).length;
});
watch(link.plan, (plan) => plan && open(plan), { immediate: true });

/** Turns to a plan's week and shows its delivery as soon as the week holds it. */
function open(plan: ScheduleModel): void {
  week.show(plan);
  opened.value = new Set([plan.id]);
  const stop = watch(
    () => weekPlans.value.some((item) => item.id === plan.id),
    async (isShown) => {
      if (!isShown) return;
      await nextTick();
      stop();
      agenda.value?.querySelector(`#plan-${CSS.escape(plan.id)}`)?.scrollIntoView({ block: 'start' });
    },
    { immediate: true, flush: 'post' },
  );
}

/** Resolves what happened to one plan. */
function stateOf(plan: ScheduleModel): DeliveryState {
  return DeliveryExtensions.stateOf(plan, operations.value.get(plan.id), now.value);
}

/** Resolves why a plan's delivery needs a look, `null` when nothing does. */
function reasonOf(plan: ScheduleModel): string | null {
  if (desk.isUnheardPlan(plan.id)) return UnheardDescription;
  const reason = operations.value.get(plan.id)?.message ?? plan.message;
  return DeliveryStateDisplays[stateOf(plan)].showsReason ? reason : null;
}

/** Resolves the saved post title without fabricating a missing record. */
function title(plan: ScheduleModel): string {
  const draft = workspace.value?.drafts.find((item) => item.id === plan.draftId);
  return plan.draftTitle ?? (draft?.revision === plan.draftRevision ? draft.title : ui('Saved post'));
}

/** Whether the listed draft moved past the planned revision. */
function isChanged(plan: ScheduleModel): boolean {
  return DeliveryExtensions.isChanged(
    plan,
    workspace.value?.drafts.find((item) => item.id === plan.draftId),
  );
}

/** Whether nothing but the plan itself has to be withdrawn. */
function isPlanOnly(plan: ScheduleModel): boolean {
  return plan.status === 'planned' && !operations.value.has(plan.id);
}

function toggle(id: string): void {
  const next = new Set(opened.value);
  if (!next.delete(id)) next.add(id);
  opened.value = next;
}

/** Withdraws a plan nobody queued, once its operator agrees. */
async function cancel(plan: ScheduleModel): Promise<void> {
  const accepted = await confirm.value?.confirm({
    title: 'Cancel this plan?',
    description: 'The post stays in Posts, but nothing goes out at this time. To send it, create a new plan.',
    action: 'Cancel plan',
  });
  if (!accepted) return;
  await cancelPlan(plan, 'The plan is cancelled.');
}
</script>

<template>
  <div class="space-y-7">
    <div class="flex flex-wrap items-start justify-between gap-4">
      <div>
        <p class="text-xs uppercase tracking-widest text-primary">{{ ui('Post calendar') }}</p>
        <h1 class="mt-2 font-editorial text-3xl">{{ ui('Steady, without rushing.') }}</h1>
        <p class="mt-3 max-w-xl text-sm leading-7 text-muted-foreground">
          {{ ui('Times use Tashkent. Planned means the post has not been published yet.') }}
        </p>
      </div>
      <Button class="min-h-11" @click="desk.navigate('/posts')"
        ><Icon :icon="Plus" :size="16" class="mr-2" />{{ ui('Choose a post') }}</Button
      >
    </div>
    <p v-if="link.isReading.value" class="text-xs text-muted-foreground" role="status">
      {{ ui('Opening the linked plan…') }}
    </p>
    <Alert
      v-else-if="link.isMissing.value"
      severity="warning"
      :title="ui('Plan not found')"
      :description="ui('The link names a plan that is no longer there. The current week is shown.')"
    />
    <Alert
      v-else-if="link.hasFailed.value"
      severity="warning"
      :title="ui('The linked plan could not be read')"
      :description="ui('The current week is shown meanwhile.')"
    >
      <template #actions>
        <Button size="sm" variant="outline" class="min-h-11 lg:min-h-0" @click="link.retry">{{ ui('Retry') }}</Button>
      </template>
    </Alert>
    <section class="overflow-hidden rounded-2xl border border-border bg-card" :aria-label="ui('Week')">
      <div class="flex flex-wrap items-center justify-between gap-3 border-b border-border px-6 py-5">
        <div class="flex items-center gap-3">
          <Icon :icon="CalendarDays" :size="19" class="text-primary" />
          <h2 class="text-sm font-semibold" aria-live="polite">
            {{ formatDate(`${days[0]?.date}T00:00:00Z`) }} — {{ formatDate(`${days[6]?.date}T00:00:00Z`) }}
          </h2>
        </div>
        <div class="flex items-center gap-1">
          <Button variant="ghost" class="min-h-11 min-w-11" :aria-label="ui('Previous week')" @click="offset--"
            ><Icon :icon="ChevronLeft" :size="17" /></Button
          ><Button variant="ghost" class="min-h-11" @click="offset = 0">{{ ui('This week') }}</Button
          ><Button variant="ghost" class="min-h-11 min-w-11" :aria-label="ui('Next week')" @click="offset++"
            ><Icon :icon="ChevronRight" :size="17"
          /></Button>
        </div>
      </div>
      <div class="grid grid-cols-1 divide-y divide-border md:grid-cols-7 md:divide-x md:divide-y-0">
        <div
          v-for="day in days"
          :key="day.date"
          :class="['min-w-0 px-3 py-3 md:min-h-48 md:px-1 xl:px-3', day.date === today ? 'bg-primary-soft/40' : '']"
        >
          <div class="flex items-center justify-between text-xs">
            <span class="text-muted-foreground">{{
              formatDate(`${day.date}T00:00:00Z`, { weekday: 'short', day: undefined, month: undefined })
            }}</span
            ><span
              :class="[
                'flex h-7 w-7 items-center justify-center rounded-full',
                day.date === today ? 'bg-primary text-primary-foreground' : 'font-semibold',
              ]"
              >{{ Number(day.date.slice(8)) }}</span
            >
          </div>
          <button
            v-for="item in day.plans"
            :key="item.id"
            type="button"
            class="mt-3 w-full rounded-lg border border-border bg-card p-2 text-left md:px-1 xl:px-2"
            @click="desk.navigate(`/posts/${item.draftId}`)"
          >
            <p class="line-clamp-2 break-words text-xs font-semibold">{{ title(item) }}</p>
            <p class="my-2 text-[10px] text-muted-foreground">
              {{ OperationsExtensions.channels[item.channel] ?? item.channel }} ·
              {{
                formatDate(item.scheduledAt, { hour: '2-digit', minute: '2-digit', day: undefined, month: undefined })
              }}
            </p>
            <DeliveryStateIndicator :state="stateOf(item)" />
            <p v-if="isChanged(item)" class="mt-2 text-[10px] leading-5 text-warning">
              {{ ui('The draft was updated. Open the current revision.') }}
            </p>
          </button>
        </div>
      </div>
    </section>
    <div class="rounded-xl border border-warning/20 bg-warning-soft p-4 text-xs leading-6 text-warning-soft-foreground">
      {{
        ui(
          'For disconnected channels, the saved time is a manual publishing plan. Connecting the channel later does not send earlier plans automatically.',
        )
      }}
    </div>
    <section class="rounded-2xl border border-border bg-card p-6">
      <h2 class="font-editorial text-2xl">{{ ui('Plans of this week') }}</h2>
      <p v-if="elsewhere" class="mt-2 flex flex-wrap items-center gap-2 text-xs text-warning">
        {{ ui('Deliveries of other weeks that wait for you: {count}.', { count: elsewhere }) }}
        <Button variant="outline" size="sm" class="min-h-11 lg:min-h-0" @click="desk.navigate('/monitoring')">{{
          ui('Open Monitoring')
        }}</Button>
      </p>
      <p v-if="approvalRefusal" class="mt-2 text-xs text-warning">{{ ui(approvalRefusal) }}</p>
      <p v-if="isReading" class="mt-2 text-xs text-muted-foreground" role="status">
        {{ ui('Reading every plan of this week…') }}
      </p>
      <p v-else-if="hasFailed" class="mt-2 flex flex-wrap items-center gap-2 text-xs text-warning" role="alert">
        {{ ui('Some plans of this week could not be read, so the list may be incomplete.') }}
        <Button variant="outline" size="sm" class="min-h-11 lg:min-h-0" @click="retry">{{ ui('Retry') }}</Button>
      </p>
      <div v-if="agendaPlans.length" ref="agenda" class="mt-4 divide-y divide-border">
        <article
          v-for="item in agendaPlans"
          :id="`plan-${item.id}`"
          :key="item.id"
          class="flex scroll-mt-4 flex-wrap items-center justify-between gap-x-4 gap-y-2 py-5"
        >
          <div class="min-w-0 flex-1 basis-60">
            <button
              type="button"
              class="min-h-11 text-left text-sm font-semibold hover:text-primary lg:min-h-0"
              @click="desk.navigate(`/posts/${item.draftId}`)"
            >
              {{ title(item) }}
            </button>
            <p class="mt-1 text-xs text-muted-foreground">
              {{ OperationsExtensions.channels[item.channel] ?? item.channel }} ·
              {{ formatDate(item.scheduledAt, { hour: '2-digit', minute: '2-digit' }) }} ·
              {{ ui('revision {revision}', { revision: item.draftRevision }) }}
            </p>
            <p v-if="!opened.has(item.id) && reasonOf(item)" class="mt-1 max-w-2xl text-xs leading-6 text-warning">
              {{ ui('Reason:') }} {{ ui(reasonOf(item)) }}
            </p>
            <p v-if="item.externalId" class="mt-1 break-all text-xs text-muted-foreground">
              {{ ui('Publication confirmation:') }} {{ item.externalId }}
            </p>
            <p v-if="isChanged(item)" class="mt-1 text-[10px] leading-5 text-warning">
              {{ ui('The draft was updated. Open the current revision.') }}
            </p>
          </div>
          <DeliveryStateIndicator :state="stateOf(item)" />
          <div class="flex flex-wrap gap-1">
            <RightsButton
              v-if="DeliveryExtensions.canMove(item, operations.get(item.id))"
              needs="approve"
              :approvers-only="ApproversOnly"
              variant="ghost"
              class="min-h-11"
              :is-disabled="desk.busy.value !== null"
              @click="moving = item"
              ><Icon :icon="CalendarClock" :size="15" class="mr-1" />{{ ui('Move') }}</RightsButton
            >
            <RightsButton
              v-if="isPlanOnly(item)"
              needs="approve"
              :approvers-only="ApproversOnly"
              variant="ghost"
              class="min-h-11"
              :is-disabled="desk.busy.value !== null"
              @click="cancel(item)"
              ><Icon :icon="X" :size="15" class="mr-1" />{{ ui('Cancel') }}</RightsButton
            >
            <Button
              variant="outline"
              class="min-h-11"
              :aria-expanded="opened.has(item.id)"
              :aria-controls="opened.has(item.id) ? `delivery-${item.id}` : undefined"
              @click="toggle(item.id)"
              >{{ ui('Delivery')
              }}<Icon
                :icon="ChevronDown"
                :size="15"
                :class="['ml-1 transition-transform', opened.has(item.id) ? 'rotate-180' : '']"
            /></Button>
          </div>
          <div v-if="opened.has(item.id)" :id="`delivery-${item.id}`" class="w-full">
            <DeliveryPanel :plan="item" @reviewing="hold(item, $event)" />
          </div>
        </article>
      </div>
      <p v-else-if="!isReading && !hasFailed" class="query-label">{{ ui('No plans in this week') }}</p>
    </section>
    <MovePlanModal v-model:plan="moving" />
    <ConfirmModal ref="confirm" />
  </div>
</template>
