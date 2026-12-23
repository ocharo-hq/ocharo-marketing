<script setup lang="ts">
import { computed } from 'vue';
import { Ellipsis } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuTrigger,
  MenuItem,
  MenuLabel,
} from '@wod-sdk-beta/fe/presentation/nav';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../application/common';

/** Defines props for the acts on one stored image. */
interface AssetActionsMenuProps {
  /** The image's file name, for the menu's accessible name. */
  readonly fileName: string;
  readonly isArchived: boolean;
  /** Whether the open post holds the image, which must stay in the library then. */
  readonly isChosen?: boolean;
}

/** Renders the menu that archives, restores or deletes an image. */
defineOptions({ name: 'AssetActionsMenu' });
const props = defineProps<AssetActionsMenuProps>();
const emit = defineEmits<{ archive: []; restore: []; remove: [] }>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const { editRefusal } = useRights();
/** Why the image has to stay as it is, `null` while it can change. */
const refusal = computed(() => editRefusal.value ?? (props.isChosen ? 'Take it out of this post first.' : null));
</script>

<template>
  <div>
    <DropdownMenu>
      <DropdownMenuTrigger as-child>
        <Button
          variant="ghost"
          size="sm"
          class="min-h-11 min-w-11 px-0 lg:min-h-8 lg:min-w-8"
          :aria-label="t('Actions for {title}', { title: props.fileName })"
          :is-disabled="desk.busy.value !== null"
          ><Icon :icon="Ellipsis" :size="15"
        /></Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent>
        <MenuLabel v-if="refusal">{{ t(refusal) }}</MenuLabel>
        <MenuItem v-if="props.isArchived" :is-disabled="editRefusal !== null" @select="emit('restore')">{{
          t('Restore')
        }}</MenuItem>
        <MenuItem v-else :is-disabled="refusal !== null" @select="emit('archive')">{{ t('Archive') }}</MenuItem>
        <MenuItem class="text-destructive" :is-disabled="refusal !== null" @select="emit('remove')"
          >{{ t('Delete') }}…</MenuItem
        >
      </DropdownMenuContent>
    </DropdownMenu>
  </div>
</template>
