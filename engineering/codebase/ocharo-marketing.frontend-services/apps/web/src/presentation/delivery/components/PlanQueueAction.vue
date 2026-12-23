<script setup lang="ts">
import { computed, watch } from 'vue';

import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { useDeliveryReview, useNow } from '../../../application/deliveries';
import { DeliveryExtensions, DeliveryState, type ScheduleModel } from '../../../domain/marketing';
import { DeliveryApproversOnly } from '../DeliveryStateDisplays';
import DeliveryStateText from '../DeliveryStateText.vue';
import DeliveryReviewModal from './DeliveryReviewModal.vue';

/** Defines props for queueing one plan. */
interface PlanQueueActionProps {
  readonly plan: ScheduleModel;
  /** The planned post's title, for the button's accessible name. */
  readonly title: string;
}

/** Renders the queueing of one plan: where its delivery stands, what stops it and its authorization. */
defineOptions({ name: 'PlanQueueAction' });
const props = defineProps<PlanQueueActionProps>();
/** `reviewing` tells whether the authorization is open, so the plan can stay on screen through it. */
const emit = defineEmits<{ reviewing: [isOpen: boolean] }>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const now = useNow();
const delivery = useDeliveryReview(() => props.plan);
const { blockers, confirmation } = delivery;
const operation = computed(() => DeliveryExtensions.operationOf(desk.workspace.value, props.plan.id));
const canQueue = computed(() => DeliveryExtensions.canQueue(props.plan, operation.value));
const state = computed(() => DeliveryExtensions.stateOf(props.plan, operation.value, now.value));
const isUnheard = computed(() => desk.isUnheardPlan(props.plan.id));
/** Whether the state's name says too little: a lost answer, or a delivery that did not simply wait. */
const needsText = computed(
  () => isUnheard.value || (operation.value !== undefined && state.value !== DeliveryState.Queued),
);

watch(confirmation.isOpen, (isOpen) => emit('reviewing', isOpen));
</script>

<template>
  <DeliveryStateText v-if="needsText" :state="state" :is-unheard="isUnheard" :reason="operation?.message" />
  <div v-if="canQueue" class="mt-2">
    <ul v-if="blockers.length" class="mb-2 list-disc space-y-1 pl-4 text-xs leading-6 text-muted-foreground">
      <li v-for="reason in blockers" :key="reason">{{ t(reason) }}</li>
    </ul>
    <RightsButton
      needs="approve"
      :approvers-only="DeliveryApproversOnly"
      variant="outline"
      size="sm"
      class="min-h-11 lg:min-h-0"
      :aria-label="
        operation
          ? t('Review and queue again: {title}', { title: props.title })
          : t('Review delivery of {title}', { title: props.title })
      "
      :is-disabled="blockers.length > 0 || desk.busy.value !== null"
      @click="delivery.begin()"
      >{{ operation ? t('Review and queue again') : t('Review delivery') }}</RightsButton
    >
  </div>
  <DeliveryReviewModal :delivery="delivery" />
</template>
