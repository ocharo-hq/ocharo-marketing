<script setup lang="ts">
import { computed, ref, watch } from 'vue';

import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import {
  Modal,
  ModalContent,
  ModalDescription,
  ModalFooter,
  ModalHeader,
  ModalTitle,
} from '@wod-sdk-beta/fe/presentation/overlays';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import type { PostEditor } from '../../../application/posts';
import { ChannelTypeLabels, type ChannelType } from '../../../domain/marketing';
import BreachList from './BreachList.vue';
import PlanTimeField from './PlanTimeField.vue';

/** Defines props for planning the reviewed version of a post. */
interface PlanPostModalProps {
  readonly editor: PostEditor;
}

/** Renders the question where and when the reviewed post goes out; only its own channels can be chosen. */
defineOptions({ name: 'PlanPostModal' });
const props = defineProps<PlanPostModalProps>();
const isOpen = defineModel<boolean>('open', { required: true });
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const { form, breaches, plan } = props.editor;
const wallTime = ref('');
/** The chosen channel; `null` while the post is written for none. */
const channel = ref<ChannelType | null>(form.channels[0] ?? null);
/** The limits the post breaks on the chosen channel. */
const channelBreaches = computed(() => breaches.value.filter((item) => item.channel === channel.value));

watch(isOpen, (open) => {
  if (!open || (channel.value && form.channels.includes(channel.value))) return;
  channel.value = form.channels[0] ?? null;
});

/** Names a channel. */
function channelLabel(id: ChannelType): string {
  return ChannelTypeLabels[id];
}

/** Plans the post and closes; a refused plan keeps what was chosen. */
async function submit(): Promise<void> {
  if (channel.value && (await plan(channel.value, wallTime.value))) isOpen.value = false;
}
</script>

<template>
  <Modal v-model:open="isOpen">
    <ModalContent class="max-w-md">
      <ModalHeader>
        <ModalTitle>{{ t('Schedule post') }}</ModalTitle>
        <ModalDescription>{{
          t('Times use Tashkent. On disconnected channels the post remains a plan.')
        }}</ModalDescription>
      </ModalHeader>
      <div class="my-5 space-y-4">
        <PlanTimeField v-model="wallTime" />
        <fieldset>
          <legend class="text-xs font-semibold">{{ t('Scheduling channel') }}</legend>
          <div class="mt-2 flex flex-wrap gap-2">
            <button
              v-for="id in form.channels"
              :key="id"
              type="button"
              :class="[
                'min-h-11 rounded-full border px-4 text-xs lg:min-h-9',
                channel === id ? 'border-primary bg-primary-soft text-primary' : 'border-border text-muted-foreground',
              ]"
              :aria-pressed="channel === id"
              @click="channel = id"
            >
              {{ channelLabel(id) }}
            </button>
          </div>
        </fieldset>
        <BreachList :breaches="channelBreaches" />
      </div>
      <ModalFooter>
        <Button variant="outline" class="min-h-11 lg:min-h-0" @click="isOpen = false">{{ t('Cancel') }}</Button>
        <RightsButton
          needs="approve"
          class="min-h-11 lg:min-h-0"
          :is-loading="desk.busy.value === 'schedule'"
          :is-disabled="!wallTime || !channel || desk.busy.value !== null"
          @click="submit"
          >{{ t('Add to plan') }}</RightsButton
        >
      </ModalFooter>
    </ModalContent>
  </Modal>
</template>
