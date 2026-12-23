<script setup lang="ts">
import { History, RotateCcw } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { RevisionSummary } from '../../../domain/blog/BlogModels';
import ReadFailureNote from '../components/ReadFailureNote.vue';

/** Defines props for a story's saved revisions. */
interface StoryHistoryPanelProps {
  readonly history: readonly RevisionSummary[];
  /** The revision that is open now. */
  readonly revision: number;
  readonly hasFailed: boolean;
  /** Why no revision can be restored now; `null` when one can. */
  readonly refusal: string | null;
}

/** Renders a story's saved revisions, each with a way back to it. */
defineOptions({ name: 'StoryHistoryPanel' });
const props = defineProps<StoryHistoryPanelProps>();
const emit = defineEmits<{ restore: [revision: number]; retry: [] }>();
const { t: ui, formatWhen } = useUiLocale();
</script>

<template>
  <section class="panel" aria-labelledby="history">
    <h2 id="history" class="flex items-center gap-2 font-editorial text-2xl">
      <Icon :icon="History" :size="18" />{{ ui('History') }}
    </h2>
    <ReadFailureNote v-if="props.hasFailed" class="mt-3" message="The history could not load." @retry="emit('retry')" />
    <ol class="mt-3 max-h-72 space-y-2 overflow-y-auto text-sm">
      <li
        v-for="entry in props.history"
        :key="entry.revision"
        class="flex items-start justify-between gap-2 rounded-lg border border-border px-3 py-2"
      >
        <div>
          <p class="font-semibold">v{{ entry.revision }} · {{ entry.summary }}</p>
          <p class="text-xs text-muted-foreground">{{ formatWhen(entry.savedAt) }}</p>
        </div>
        <Button
          v-if="entry.revision !== props.revision"
          size="sm"
          variant="ghost"
          tone="neutral"
          class="shrink-0"
          :is-unavailable="props.refusal !== null"
          :unavailable-label="ui(props.refusal)"
          @click="emit('restore', entry.revision)"
        >
          <template #leading><Icon :icon="RotateCcw" :size="13" /></template>
          {{ ui('Restore') }}
        </Button>
      </li>
    </ol>
  </section>
</template>
