<script setup lang="ts">
import { computed, ref, shallowRef, watch } from 'vue';

import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { Alert } from '@wod-sdk-beta/fe/presentation/feedback';
import {
  Modal,
  ModalContent,
  ModalDescription,
  ModalFooter,
  ModalHeader,
  ModalTitle,
} from '@wod-sdk-beta/fe/presentation/overlays';

import { useMarketingWorkspace } from '../../../application/common';
import { usePlanActs } from '../../../application/deliveries';
import type { ScheduleModel } from '../../../domain/marketing';
import PlanTimeField from './PlanTimeField.vue';

/** Renders the question when a plan goes out instead. */
defineOptions({ name: 'MovePlanModal' });
/** The plan to move, `null` while the question is closed. */
const plan = defineModel<ScheduleModel | null>('plan', { required: true });
const { t, formatWhen } = useUiLocale();
const desk = useMarketingWorkspace();
const { move } = usePlanActs();
/** The plan on screen; it stays readable while the dialog closes. */
const shown = shallowRef<ScheduleModel | null>(null);
const wallTime = ref('');
/** Where the plan stands as far as this dialog knows; the move names it, so nobody else's move is undone unseen. */
const standsAt = ref('');
/** Whether someone else moved the plan while the dialog was open. */
const isMovedMeanwhile = computed(() => shown.value !== null && standsAt.value !== shown.value.scheduledAt);
const isOpen = computed({ get: () => plan.value !== null, set: (open) => !open && (plan.value = null) });
/** Whether another time was chosen. */
const isChanged = computed(
  () => wallTime.value !== '' && wallTime.value !== TashkentExtensions.toWallTime(standsAt.value),
);

watch(
  plan,
  (next) => {
    if (!next) return;
    shown.value = next;
    standsAt.value = next.scheduledAt;
    wallTime.value = TashkentExtensions.toWallTime(next.scheduledAt);
  },
  { immediate: true, flush: 'sync' },
);

/** Moves the plan and closes, also when it can no longer move; any other refused time stays on screen. */
async function submit(): Promise<void> {
  if (!plan.value) return;
  const outcome = await move(plan.value, standsAt.value, wallTime.value);
  standsAt.value = outcome.standsAt;
  if (outcome.isOver) plan.value = null;
}
</script>

<template>
  <Modal v-model:open="isOpen">
    <ModalContent class="max-w-md">
      <ModalHeader>
        <ModalTitle>{{ t('Move this plan') }}</ModalTitle>
        <ModalDescription>{{
          t('{title} is planned for {time}. Choose another Tashkent time.', {
            title: shown?.draftTitle ?? t('Saved post'),
            time: formatWhen(standsAt),
          })
        }}</ModalDescription>
      </ModalHeader>
      <Alert
        v-if="isMovedMeanwhile && isOpen"
        class="mt-4"
        severity="warning"
        :title="t('Someone else moved this plan')"
        :description="
          t('It stands at {time} now. Your time is still here; Move plan puts it there instead.', {
            time: formatWhen(standsAt),
          })
        "
      />
      <div class="my-5"><PlanTimeField :key="shown?.id" v-model="wallTime" /></div>
      <ModalFooter>
        <Button variant="outline" class="min-h-11 lg:min-h-0" @click="plan = null">{{ t('Cancel') }}</Button>
        <Button
          class="min-h-11 lg:min-h-0"
          :is-loading="desk.busy.value === 'move'"
          :is-disabled="!isChanged || desk.busy.value !== null"
          @click="submit"
          >{{ t('Move plan') }}</Button
        >
      </ModalFooter>
    </ModalContent>
  </Modal>
</template>
