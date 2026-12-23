<script setup lang="ts">
import { TriangleAlert } from 'lucide-vue-next';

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

import { useUiLocale } from './UseUiLocale';
import { useUnsavedChanges } from './UseUnsavedChanges';

/** Defines props for the unsaved-changes question of one editor. */
interface UnsavedChangesGuardProps {
  /** Whether the editor has unsaved edits or a save in flight. */
  readonly isDirty: boolean;
  /** The English source of the consequence, when the editor's differs. */
  readonly description?: string;
}

/** Renders the question an editor asks before its unsaved edits are lost. */
defineOptions({ name: 'UnsavedChangesGuard' });
const props = withDefaults(defineProps<UnsavedChangesGuardProps>(), {
  description: 'Changes are unsaved. Stay on this page or leave without saving.',
});
const { t } = useUiLocale();
const { isAsking, stay, discard, confirmDiscard } = useUnsavedChanges(() => props.isDirty);
defineExpose({ confirmDiscard });

/** Keeps the edits when the question closes without an answer. */
function setOpen(open: boolean): void {
  if (!open && isAsking.value) stay();
}
</script>

<template>
  <AlertModal :open="isAsking" @update:open="setOpen">
    <AlertModalContent class="max-w-md">
      <ModalHeader>
        <ModalTitle class="flex items-center gap-2">
          <Icon :icon="TriangleAlert" :size="18" class="shrink-0 text-warning" />{{ t('Unsaved changes') }}
        </ModalTitle>
        <ModalDescription>{{ t(props.description) }}</ModalDescription>
      </ModalHeader>
      <ModalFooter>
        <AlertModalCancel>{{ t('Continue editing') }}</AlertModalCancel>
        <AlertModalAction @action="discard">{{ t('Leave without saving') }}</AlertModalAction>
      </ModalFooter>
    </AlertModalContent>
  </AlertModal>
</template>
