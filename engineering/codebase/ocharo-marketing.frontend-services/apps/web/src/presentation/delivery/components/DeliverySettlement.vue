<script setup lang="ts">
import { computed, shallowRef, useId, watch } from 'vue';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { TextInput } from '@wod-sdk-beta/fe/presentation/forms';
import {
  Modal,
  ModalBody,
  ModalContent,
  ModalDescription,
  ModalFooter,
  ModalHeader,
  ModalTitle,
} from '@wod-sdk-beta/fe/presentation/overlays';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { useDeliverySettlement } from '../../../application/deliveries';
import {
  ChannelType,
  ChannelTypeLabels,
  ConfirmedOutcomeType,
  type PublicationOperationModel,
} from '../../../domain/marketing';

/** Defines props for settling one unknown delivery. */
interface DeliverySettlementProps {
  readonly operation: PublicationOperationModel;
  /** Why a person without approval access cannot settle it. */
  readonly approversOnly: string;
}

/** @internal The prefix a Telegram channel's id carries and its private post address leaves out. */
const TelegramIdPrefix = /^-100/;

/** Renders the two answers an operator can give for a delivery nobody can prove. */
defineOptions({ name: 'DeliverySettlement' });
const props = defineProps<DeliverySettlementProps>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const { answer, post, refusal, begin, dismiss, settle } = useDeliverySettlement(() => props.operation);
const postId = useId();
const refusalId = useId();
/** The answer on screen; it stays readable while the dialog closes. */
const shownOutcome = shallowRef<ConfirmedOutcomeType>(ConfirmedOutcomeType.Sent);
watch(answer, (next) => next && (shownOutcome.value = next.outcome), { flush: 'sync' });
const isSent = computed(() => shownOutcome.value === ConfirmedOutcomeType.Sent);
const channel = computed(
  () => (ChannelTypeLabels as Readonly<Record<string, string>>)[props.operation.provider] ?? props.operation.provider,
);
const isBusy = computed(() => desk.busy.value !== null);
/** An address of the kind the API takes for this very channel; a private one has no public name. */
const postExample = computed(() => {
  const { username, destinationId } = props.operation.snapshot.identity;
  if (props.operation.provider === ChannelType.X) return `https://x.com/${username ?? 'i'}/status/123`;
  if (props.operation.provider !== ChannelType.Telegram) return '';
  return `https://t.me/${username ?? `c/${destinationId.replace(TelegramIdPrefix, '')}`}/123`;
});

function setOpen(open: boolean): void {
  if (!open) dismiss();
}
</script>

<template>
  <div class="mt-4 rounded-lg border border-border bg-card p-4">
    <p class="text-sm font-semibold">{{ t('Did the post go out?') }}</p>
    <p class="mt-1 text-xs leading-6 text-muted-foreground">
      {{ t('Look at {channel} first. Your answer is saved under your account; it sends nothing.', { channel }) }}
    </p>
    <div class="mt-3 flex flex-wrap gap-2">
      <RightsButton
        needs="approve"
        :approvers-only="props.approversOnly"
        size="sm"
        variant="outline"
        class="min-h-11 lg:min-h-0"
        :is-disabled="isBusy"
        @click="begin(ConfirmedOutcomeType.Sent)"
        >{{ t('It is on the channel') }}</RightsButton
      >
      <RightsButton
        needs="approve"
        :approvers-only="props.approversOnly"
        size="sm"
        variant="outline"
        class="min-h-11 lg:min-h-0"
        :is-disabled="isBusy"
        @click="begin(ConfirmedOutcomeType.NotSent)"
        >{{ t('It is not there') }}</RightsButton
      >
    </div>
    <Modal :open="answer !== null" @update:open="setOpen">
      <ModalContent size="md">
        <ModalHeader>
          <ModalTitle>{{ isSent ? t('Confirm the post went out') : t('Confirm the post did not go out') }}</ModalTitle>
          <ModalDescription>{{
            isSent
              ? t('The plan closes as published on {channel}, and the post cannot be queued again.', { channel })
              : t(
                  'The post can be queued again. If it is on {channel} after all, queueing it again publishes it twice.',
                  { channel },
                )
          }}</ModalDescription>
        </ModalHeader>
        <ModalBody class="space-y-3">
          <p class="text-sm font-semibold">{{ props.operation.snapshot.draft.title }}</p>
          <form v-if="isSent" :id="`${postId}-form`" @submit.prevent="settle">
            <label :for="postId" class="block text-xs font-semibold">{{ t('Address or id of the post') }}</label>
            <TextInput
              :id="postId"
              v-model="post"
              class="mt-1"
              autocomplete="off"
              :placeholder="postExample"
              :aria-invalid="refusal !== '' || undefined"
              :aria-describedby="refusal ? refusalId : undefined"
            />
          </form>
          <p v-if="refusal" :id="refusalId" role="alert" class="text-xs leading-6 text-destructive">
            {{ t(refusal) }}
          </p>
        </ModalBody>
        <ModalFooter>
          <Button variant="outline" class="min-h-11 lg:min-h-0" :is-disabled="isBusy" @click="dismiss">{{
            t('Go back')
          }}</Button>
          <Button
            class="min-h-11 lg:min-h-0"
            :is-disabled="isBusy"
            :is-loading="desk.busy.value === 'confirm'"
            @click="settle"
            >{{ isSent ? t('Confirm it was sent') : t('Confirm it was not sent') }}</Button
          >
        </ModalFooter>
      </ModalContent>
    </Modal>
  </div>
</template>
