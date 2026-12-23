<script setup lang="ts">
import { computed, useTemplateRef } from 'vue';
import { RefreshCw } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../application/common';
import { useDeliveryReview, useNow, usePlanActs } from '../../application/deliveries';
import { DeliveryExtensions, DeliveryState, PublicationStatus, type ScheduleModel } from '../../domain/marketing';
import DeliveryAttempts from './components/DeliveryAttempts.vue';
import DeliveryReviewModal from './components/DeliveryReviewModal.vue';
import DeliverySettlement from './components/DeliverySettlement.vue';
import { DeliveryStateDisplays, UnheardDescription } from './DeliveryStateDisplays';
import DeliveryStateIndicator from './DeliveryStateIndicator.vue';

/** Defines props for the delivery of one plan. */
interface DeliveryPanelProps {
  readonly plan: ScheduleModel;
}

/** @internal The English source of who may act on a delivery. */
const ApproversOnly = 'Only people with approval access can queue, cancel or settle a delivery.';

/** Renders what happened to one plan's delivery and what its operator may do next. */
defineOptions({ name: 'DeliveryPanel' });
const props = defineProps<DeliveryPanelProps>();
const { t: ui, formatDate } = useUiLocale();
const desk = useMarketingWorkspace();
const now = useNow();
const delivery = useDeliveryReview(() => props.plan);
const { blockers } = delivery;
const { cancel: cancelPlan } = usePlanActs();
const { approvalRefusal } = useRights(ApproversOnly);
const confirm = useTemplateRef<InstanceType<typeof ConfirmModal>>('confirm');
const operation = computed(() => DeliveryExtensions.operationOf(desk.workspace.value, props.plan.id));
const state = computed(() => DeliveryExtensions.stateOf(props.plan, operation.value, now.value));
const display = computed(() => DeliveryStateDisplays[state.value]);
/** Whether the last act on this delivery may be done although the desk does not show it. */
const isUnheard = computed(() => desk.isUnheardPlan(props.plan.id));
const canReconcile = computed(
  () => operation.value !== undefined && DeliveryExtensions.canReadReceipt(desk.workspace.value, operation.value),
);
/** Whether the plan may be queued: for the first time, or again after a delivery that sent nothing. */
const canReview = computed(() => (operation.value ? operation.value.canQueueAgain : props.plan.status === 'planned'));
/** The post's address, when it is safe to open. */
const postUrl = computed(() => {
  const url = operation.value?.receipt?.confirmation?.postUrl;
  return url?.startsWith('https://') ? url : null;
});

function time(instant: string): string {
  return formatDate(instant, { hour: '2-digit', minute: '2-digit' });
}

/** Reads the saved receipt from the channel; it never posts. */
async function reconcile() {
  if (!canReconcile.value) return;
  const result = await desk.reconcilePublication(props.plan.id);
  if (result.ok)
    desk.notice.value =
      result.value.status === PublicationStatus.Published
        ? 'The channel confirmed the post. Nothing was sent again.'
        : 'The channel did not confirm the post. Its outcome is still unknown.';
}

/** Withdraws a delivery that has not started, once its operator agrees. */
async function cancel() {
  const accepted = await confirm.value?.confirm({
    title: 'Cancel this delivery?',
    description: 'The post leaves the queue and does not go out. To send it later, create a new plan.',
    action: 'Cancel delivery',
  });
  if (!accepted) return;
  await cancelPlan(props.plan, 'The delivery is cancelled. Nothing was sent.');
}
</script>

<template>
  <div class="mt-4 rounded-xl border border-border bg-muted/30 p-4">
    <div class="flex flex-wrap items-center gap-3">
      <span class="text-xs font-semibold">{{ ui('Delivery') }}</span>
      <DeliveryStateIndicator :state="state" />
    </div>
    <p v-if="isUnheard" class="mt-2 text-sm leading-6 text-warning" role="status">{{ ui(UnheardDescription) }}</p>
    <p v-else class="mt-2 text-sm leading-6">{{ ui(display.description) }}</p>
    <p v-if="approvalRefusal" class="mt-1 text-xs leading-6 text-warning">{{ ui(approvalRefusal) }}</p>
    <template v-if="operation">
      <p v-if="display.showsReason && operation.message" class="mt-1 text-xs leading-6 text-warning">
        {{ ui('Reason:') }} {{ ui(operation.message) }}
      </p>
      <p v-if="operation.nextAttemptAt" class="mt-1 text-xs">
        {{ ui('Next attempt: {time} Tashkent', { time: time(operation.nextAttemptAt) }) }}
      </p>
      <p v-if="operation.receipt?.confirmation" class="mt-1 text-xs text-muted-foreground">
        {{ ui('Confirmed by an operator: {time}', { time: time(operation.receipt.confirmation.confirmedAt) }) }}
      </p>
      <a
        v-if="postUrl"
        :href="postUrl"
        target="_blank"
        rel="noopener noreferrer"
        class="inline-block break-all py-3.5 text-xs text-primary"
        >{{ postUrl }}</a
      >
      <DeliverySettlement v-if="operation.canConfirm" :operation="operation" :approvers-only="ApproversOnly" />
      <div v-if="operation.canReconcile" class="mt-3">
        <RightsButton
          needs="approve"
          :approvers-only="ApproversOnly"
          size="sm"
          variant="outline"
          class="min-h-11 lg:min-h-0"
          :is-disabled="!canReconcile || desk.busy.value !== null"
          :is-loading="desk.busy.value === 'reconcile'"
          @click="reconcile"
          >{{ ui('Check channel confirmation') }}</RightsButton
        >
        <p class="mt-2 text-[11px] leading-6 text-muted-foreground">
          {{ ui('This X read request may use credits. No new post will be sent.') }}
        </p>
      </div>
      <details class="mt-1 text-xs">
        <summary class="cursor-pointer py-3.5 font-semibold text-primary">
          {{ ui('The exact text and images to send') }}
        </summary>
        <p class="text-sm font-semibold">
          {{
            ui('{title} · revision {revision}', {
              title: operation.snapshot.draft.title,
              revision: operation.snapshot.draft.revision,
            })
          }}
        </p>
        <p class="mt-1 break-words leading-6">
          {{ operation.snapshot.identity.displayName }} · {{ time(operation.dueAt) }} {{ ui('· Tashkent') }}
        </p>
        <p class="break-all text-[11px] text-muted-foreground">
          {{
            ui('Account {account} · destination {destination} · connection revision {revision}', {
              account: operation.snapshot.identity.accountId,
              destination: operation.snapshot.identity.destinationId,
              revision: operation.snapshot.identity.revision,
            })
          }}
        </p>
        <p
          v-if="operation.receipt && state !== DeliveryState.ConfirmedNotSent"
          class="break-all text-[11px] text-muted-foreground"
        >
          {{ ui('Channel confirmation:') }} {{ operation.receipt.externalId }} ·
          {{ ui(operation.receipt.stage.replaceAll('_', ' ')) }}
        </p>
        <p class="mt-3 whitespace-pre-wrap break-words leading-6">
          {{ operation.snapshot.draft.caption || ui('No text entered.') }}
        </p>
        <div class="mt-3 flex flex-wrap gap-3">
          <div v-for="media in operation.snapshot.media" :key="media.assetId" class="max-w-36">
            <img
              :src="`/api/marketing/assets/${encodeURIComponent(media.assetId)}`"
              :alt="media.fileName"
              loading="lazy"
              class="h-32 w-28 rounded-lg bg-card object-contain"
            />
            <p class="mt-1 break-all text-[10px]">{{ media.fileName }}</p>
            <details class="text-[10px] text-muted-foreground">
              <summary class="cursor-pointer py-4">{{ ui('Source provenance') }}</summary>
              <p class="break-all">SHA-256: {{ media.sha256 }}</p>
            </details>
          </div>
        </div>
      </details>
      <DeliveryAttempts :attempts="operation.priorAttempts" />
    </template>
    <template v-if="canReview">
      <ul v-if="blockers.length" class="mt-3 list-disc space-y-1 pl-4 text-xs leading-6 text-muted-foreground">
        <li v-for="reason in blockers" :key="reason">{{ ui(reason) }}</li>
      </ul>
      <p v-else class="mt-3 text-xs leading-6 text-muted-foreground">
        {{ ui('Review the approved post, image and channel destination, then confirm separately.') }}
      </p>
    </template>
    <div class="mt-3 flex flex-wrap gap-2">
      <RightsButton
        v-if="canReview"
        needs="approve"
        :approvers-only="ApproversOnly"
        size="sm"
        class="min-h-11 lg:min-h-0"
        :is-disabled="blockers.length > 0 || desk.busy.value !== null"
        @click="delivery.begin()"
        >{{ operation ? ui('Review and queue again') : ui('Review delivery') }}</RightsButton
      >
      <RightsButton
        v-if="operation?.canCancel"
        needs="approve"
        :approvers-only="ApproversOnly"
        variant="outline"
        size="sm"
        class="min-h-11 lg:min-h-0"
        :is-disabled="desk.busy.value !== null"
        @click="cancel"
        >{{ ui('Cancel queue item') }}</RightsButton
      >
      <Button
        variant="ghost"
        size="sm"
        class="min-h-11 lg:min-h-0"
        :is-disabled="desk.busy.value !== null"
        @click="desk.refresh()"
        ><Icon :icon="RefreshCw" :size="13" class="mr-1" />{{ ui('Check status') }}</Button
      >
    </div>
    <DeliveryReviewModal :delivery="delivery" />
    <ConfirmModal ref="confirm" />
  </div>
</template>
