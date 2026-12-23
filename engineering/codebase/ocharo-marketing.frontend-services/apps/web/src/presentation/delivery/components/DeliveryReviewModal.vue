<script setup lang="ts">
import { computed } from 'vue';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { Alert } from '@wod-sdk-beta/fe/presentation/feedback';
import { CheckboxInput } from '@wod-sdk-beta/fe/presentation/forms';
import {
  Modal,
  ModalBody,
  ModalContent,
  ModalDescription,
  ModalFooter,
  ModalHeader,
  ModalTitle,
} from '@wod-sdk-beta/fe/presentation/overlays';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import type { useDeliveryReview } from '../../../application/deliveries';

/** Defines props for the authorization of one delivery. */
interface DeliveryReviewModalProps {
  readonly delivery: ReturnType<typeof useDeliveryReview>;
}

/** Renders the exact post, account and time an operator authorizes. */
defineOptions({ name: 'DeliveryReviewModal' });
const props = defineProps<DeliveryReviewModalProps>();
const { t, formatDate } = useUiLocale();
const desk = useMarketingWorkspace();
const {
  review,
  blockers,
  breaches,
  hasLimitsFailed,
  refusal,
  isUnheard,
  isMoved,
  standing,
  isImmediate,
  confirmation,
} = props.delivery;
const { isOpen, acknowledged, invalidated, canConfirm } = confirmation;
const isBusy = computed(() => desk.busy.value !== null);
/** Whether the review on screen can still be authorized once acknowledged. */
const isReviewable = computed(
  () => !invalidated.value && blockers.value.length === 0 && breaches.value?.length === 0 && !isBusy.value,
);
/** Whether the answer about the channel limits is still on its way. */
const isChecking = computed(() => !blockers.value.length && !hasLimitsFailed.value && !breaches.value);

function setOpen(open: boolean): void {
  if (!open) confirmation.dismiss();
}

/** Opens the post, so its text or image can be fixed. */
function openPost(id: string): void {
  confirmation.dismiss();
  desk.navigate(`/posts/${id}`);
}
</script>

<template>
  <Modal :open="isOpen" @update:open="setOpen">
    <ModalContent size="lg">
      <ModalHeader>
        <ModalTitle>{{ t('Authorize delivery') }}</ModalTitle>
        <ModalDescription>{{
          isImmediate
            ? t('The planned time has passed. This post goes out as soon as you queue it.')
            : t('You authorize this exact post for this account at the planned time.')
        }}</ModalDescription>
      </ModalHeader>
      <ModalBody v-if="review" class="space-y-4">
        <div class="rounded-xl bg-muted p-4">
          <p class="font-semibold">
            {{ t('{title} · revision {revision}', { title: review.draft.title, revision: review.draft.revision }) }}
          </p>
          <p class="mt-2 text-sm">{{ review.connection.displayName }} · {{ review.connection.name }}</p>
          <p class="mt-1 break-all text-xs text-muted-foreground">
            {{
              t('Account {account} · destination {destination}', {
                account: review.connection.accountId ?? '—',
                destination: review.connection.destinationId ?? '—',
              })
            }}
          </p>
          <p class="mt-2 text-xs">
            {{ formatDate(review.dueAt, { hour: '2-digit', minute: '2-digit' }) }} {{ t('· Tashkent') }}
          </p>
        </div>
        <template v-if="!invalidated">
          <Alert
            v-if="blockers.length"
            severity="warning"
            :title="t('This post cannot be queued now')"
            :description="blockers.map((reason) => t(reason)).join(' ')"
          />
          <Alert
            v-else-if="hasLimitsFailed"
            severity="warning"
            :title="t('The channel limits could not be checked')"
            :description="t('Nothing can be queued until they are.')"
          >
            <template #actions>
              <Button size="sm" variant="outline" class="min-h-11 lg:min-h-0" @click="props.delivery.checkLimits()">{{
                t('Retry')
              }}</Button>
            </template>
          </Alert>
          <Alert v-else-if="breaches?.length" severity="danger" :title="t('This post does not fit the channel')">
            <template #description>
              <ul class="list-disc space-y-1 pl-4">
                <li v-for="breach in breaches" :key="breach.limit + breach.assetId">{{ t(breach.message) }}</li>
              </ul>
            </template>
            <template #actions>
              <Button size="sm" variant="outline" class="min-h-11 lg:min-h-0" @click="openPost(review.draft.id)">{{
                t('Open the post')
              }}</Button>
            </template>
          </Alert>
        </template>
        <p class="whitespace-pre-wrap break-words text-sm leading-7">
          {{ review.draft.caption || t('No text entered.') }}
        </p>
        <div v-if="review.assets.length" class="flex flex-wrap gap-3">
          <img
            v-for="asset in review.assets"
            :key="asset.id"
            :src="asset.url"
            :alt="asset.fileName"
            class="h-44 max-w-40 rounded-lg bg-muted object-contain"
          />
        </div>
        <p v-else class="text-xs text-muted-foreground">{{ t('Only text will be sent.') }}</p>

        <Alert
          v-if="isMoved"
          severity="warning"
          :title="t('Someone else moved this plan')"
          :description="
            t('It stands at {time} now. Nothing was queued: authorize the new time, or leave it.', {
              time: formatDate(standing.scheduledAt, { hour: '2-digit', minute: '2-digit' }),
            })
          "
        />
        <Alert
          v-else-if="refusal && isUnheard"
          severity="warning"
          :title="t('It is not known whether the post is queued')"
          :description="
            t(
              'No answer came back. Queue it again from here: it goes out once. Do not post it by hand before you know.',
            )
          "
        />
        <Alert v-else-if="refusal" severity="danger" :title="t('The post was not queued')" :description="t(refusal)" />
        <Alert
          v-if="invalidated"
          severity="warning"
          :title="t('Something changed')"
          :description="t('The post, destination or plan changed. Review the updated state.')"
        />
        <p v-else-if="isChecking" role="status" class="text-xs text-muted-foreground">
          {{ t('Checking the channel limits…') }}
        </p>

        <label class="flex min-h-11 items-start gap-3 rounded-lg border border-border p-4 text-sm leading-6"
          ><CheckboxInput v-model="acknowledged" :is-disabled="!isReviewable" /><span>{{
            isImmediate
              ? t('I authorize sending this post and its images to the shown account right away.')
              : t('I authorize sending this post and its images to the shown account at the planned time.')
          }}</span></label
        >
      </ModalBody>
      <ModalFooter>
        <Button variant="outline" class="min-h-11 lg:min-h-0" :is-disabled="isBusy" @click="confirmation.dismiss">{{
          t('Not now')
        }}</Button>
        <Button
          v-if="invalidated"
          class="min-h-11 lg:min-h-0"
          :is-disabled="blockers.length > 0"
          @click="props.delivery.begin()"
          >{{ t('Review again') }}</Button
        >
        <Button
          v-else
          class="min-h-11 lg:min-h-0"
          :is-loading="desk.busy.value === 'queue'"
          :is-disabled="!canConfirm || isBusy"
          @click="props.delivery.queue()"
          >{{ isImmediate ? t('Queue and send now') : t('Add to delivery queue') }}</Button
        >
      </ModalFooter>
    </ModalContent>
  </Modal>
</template>
