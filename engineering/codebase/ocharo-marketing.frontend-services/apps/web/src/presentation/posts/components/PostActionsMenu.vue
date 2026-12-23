<script setup lang="ts">
import { computed } from 'vue';
import { Archive, ArchiveRestore, Copy, Ellipsis, Trash2 } from 'lucide-vue-next';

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

/** Defines props for the acts on one stored post. */
interface PostActionsMenuProps {
  /** The post's title, for the menu's accessible name. */
  readonly title: string;
  readonly isArchived: boolean;
  readonly isDisabled?: boolean;
  /** Whether the post has unsaved edits, which a copy or the archive would leave out. */
  readonly hasEdits?: boolean;
}

/** Renders the menu that copies, archives, restores or deletes a post. */
defineOptions({ name: 'PostActionsMenu' });
const props = defineProps<PostActionsMenuProps>();
const emit = defineEmits<{ duplicate: []; archive: []; restore: []; remove: [] }>();
const { t } = useUiLocale();
const { editRefusal } = useRights();
/** Why the stored post can neither be copied nor archived, `null` while it can. */
const refusal = computed(
  () => editRefusal.value ?? (props.hasEdits ? 'Save your edits to copy or archive the post.' : null),
);
</script>

<template>
  <DropdownMenu>
    <DropdownMenuTrigger as-child>
      <Button
        variant="outline"
        size="sm"
        class="min-h-11 min-w-11 bg-card lg:min-h-9 lg:min-w-9"
        :aria-label="t('Actions for {title}', { title: props.title })"
        :is-disabled="props.isDisabled"
        ><Icon :icon="Ellipsis" :size="16"
      /></Button>
    </DropdownMenuTrigger>
    <DropdownMenuContent>
      <MenuLabel v-if="refusal">{{ t(refusal) }}</MenuLabel>
      <MenuItem :is-disabled="refusal !== null" @select="emit('duplicate')"
        ><Icon :icon="Copy" :size="15" />{{ t('Make a copy') }}</MenuItem
      >
      <MenuItem v-if="props.isArchived" :is-disabled="editRefusal !== null" @select="emit('restore')"
        ><Icon :icon="ArchiveRestore" :size="15" />{{ t('Restore') }}</MenuItem
      >
      <MenuItem v-else :is-disabled="refusal !== null" @select="emit('archive')"
        ><Icon :icon="Archive" :size="15" />{{ t('Archive') }}</MenuItem
      >
      <MenuItem class="text-destructive" :is-disabled="editRefusal !== null" @select="emit('remove')"
        ><Icon :icon="Trash2" :size="15" />{{ t('Delete') }}…</MenuItem
      >
    </DropdownMenuContent>
  </DropdownMenu>
</template>
