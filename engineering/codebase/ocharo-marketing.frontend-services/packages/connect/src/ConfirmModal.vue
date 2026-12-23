<script lang="ts">
/** Represents one question and the act it stands before. */
export interface ConfirmRequest {
  readonly title: string;
  /** What happens when the act runs. */
  readonly description: string;
  /** The label of the button that runs the act. */
  readonly action: string;
}
</script>

<script setup lang="ts">
import { computed, shallowRef, watch } from 'vue';
import { TriangleAlert } from 'lucide-vue-next';

import { useConfirmation } from '@wod-sdk-beta/fe/foundation/hooks';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import {
  AlertModal,
  AlertModalAction,
  AlertModalCancel,
  AlertModalContent,
  ModalDescription,
  ModalFooter,
  ModalHeader,
  ModalTitle,
} from '@wod-sdk-beta/fe/presentation/overlays';

import { FocusExtensions } from './FocusExtensions';
import { useUiLocale } from './UseUiLocale';

/** Renders the question a page asks before an act that publishes, removes or discards. */
defineOptions({ name: 'ConfirmModal' });
const { t } = useUiLocale();
const { request, confirm: open, accept, cancel } = useConfirmation<ConfirmRequest>();
/** The question on screen; it stays readable while the dialog closes. */
const shown = shallowRef<ConfirmRequest | null>(null);
const isOpen = computed(() => request.value !== null);
watch(request, (next) => next && (shown.value = next), { flush: 'sync' });
/** Gives the focus back near where the question came from, as the answer may remove its button. */
let returnFocus: (() => void) | null = null;
defineExpose({ confirm });

/** Asks the question; resolves whether the act may run. */
function confirm(next: ConfirmRequest): Promise<boolean> {
  returnFocus = document.activeElement && FocusExtensions.markPlace(document.activeElement);
  return open(next);
}

/** Answers no when the dialog closes without an answer. */
function setOpen(open: boolean): void {
  if (!open && request.value) cancel();
}
</script>

<template>
  <AlertModal :open="isOpen" @update:open="setOpen">
    <AlertModalContent class="max-w-md">
      <ModalHeader @vue:unmounted="returnFocus?.()">
        <ModalTitle class="flex items-center gap-2">
          <Icon :icon="TriangleAlert" :size="18" class="shrink-0 text-warning" />{{ t(shown?.title) }}
        </ModalTitle>
        <ModalDescription>{{ t(shown?.description) }}</ModalDescription>
      </ModalHeader>
      <ModalFooter>
        <AlertModalCancel class="min-h-11 lg:min-h-0">{{ t('Go back') }}</AlertModalCancel>
        <AlertModalAction class="min-h-11 lg:min-h-0" @action="accept">{{ t(shown?.action) }}</AlertModalAction>
      </ModalFooter>
    </AlertModalContent>
  </AlertModal>
</template>
