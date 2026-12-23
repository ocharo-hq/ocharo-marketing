<script setup lang="ts">
import { computed } from 'vue';
import { Save } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import SaveConflictAlert from '@ocharomarketing/connect/SaveConflictAlert.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ArticleDetail } from '../../../domain/blog/BlogModels';

/** Defines props for the save controls that stay at the end of the page. */
interface StorySaveBarProps {
  readonly hasUnsavedEdits: boolean;
  readonly isSaving: boolean;
  /** Why Save does nothing now; `null` when it saves. */
  readonly saveRefusal: string | null;
  readonly canDiscard: boolean;
  /** Whether a save changes a page readers see. */
  readonly isLive: boolean;
  /** The version someone else saved meanwhile. */
  readonly conflict: ArticleDetail | null;
  /** What both people changed, in words. */
  readonly overlaps: readonly string[];
  /** Their parts that may be a rewrite of mine, in words; Keep mine then saves nothing yet. */
  readonly doubles: readonly string[];
  /** Why my version cannot replace theirs. */
  readonly keepRefusal: string | null;
  readonly previewUrl: string | null;
}

/** Renders the save controls, the change note and the choice after a save conflict. */
defineOptions({ name: 'StorySaveBar' });
const note = defineModel<string>('note', { required: true });
const props = defineProps<StorySaveBarProps>();
const emit = defineEmits<{ save: []; discard: []; keep: []; take: [] }>();
const { t: ui, formatWhen } = useUiLocale();
/** What readers see of my text once it replaces theirs; empty while theirs is not on the site. */
const liveNotice = computed(() => {
  if (props.conflict?.document.status !== 'published' || props.doubles.length) return '';
  return props.isLive
    ? 'This story is live. Keep mine puts your text on its page at once.'
    : 'This story went live meanwhile. Keep mine puts your text on its page at once.';
});
</script>

<template>
  <!-- Sticks to the bottom of the frame's scrolling main region, above the phone's bottom bar. -->
  <div class="sticky bottom-0 z-30 mt-6 rounded-xl border border-border bg-card/95 backdrop-blur">
    <SaveConflictAlert
      v-if="props.conflict"
      class="m-3"
      :title="
        ui('Someone else saved this story: revision {revision}, {when}.', {
          revision: props.conflict.revision,
          when: formatWhen(props.conflict.updatedAt),
        })
      "
      description="Your edits are still here. Keep mine saves them over that version, which stays in the history. Take theirs drops them."
      :overlaps="props.overlaps"
      :doubles="props.doubles"
      :keep-refusal="props.keepRefusal"
      :is-busy="props.isSaving"
      @keep="emit('keep')"
      @take="emit('take')"
    >
      <p v-if="liveNotice" class="mt-1 text-sm font-semibold text-destructive">{{ ui(liveNotice) }}</p>
      <a
        v-if="props.previewUrl"
        :href="props.previewUrl"
        target="_blank"
        rel="noopener"
        class="text-sm font-semibold underline"
        >{{ ui('Look at their version') }}</a
      >
    </SaveConflictAlert>
    <div class="flex flex-wrap items-center gap-3 px-4 py-3 sm:px-5">
      <span :class="['text-sm', props.hasUnsavedEdits ? 'font-semibold text-warning' : 'text-muted-foreground']">{{
        props.hasUnsavedEdits ? ui('Unsaved changes') : ui('All changes saved')
      }}</span>
      <span v-if="props.hasUnsavedEdits && props.saveRefusal" class="text-xs text-warning">{{
        ui(props.saveRefusal)
      }}</span>
      <span v-else-if="props.hasUnsavedEdits && props.isLive" class="text-xs text-muted-foreground">{{
        ui('This story is live: a save changes its page at once.')
      }}</span>
      <input
        v-model="note"
        class="field max-w-xs flex-1"
        maxlength="200"
        :disabled="props.isSaving"
        :placeholder="ui('Change note (optional)')"
        :aria-label="ui('Change note')"
      />
      <Button
        class="ml-auto"
        variant="ghost"
        tone="neutral"
        :is-disabled="!props.canDiscard || props.isSaving"
        @click="emit('discard')"
        >{{ ui('Cancel') }}</Button
      >
      <!-- Never natively disabled: a keyboard user's focus stays on it through the save. -->
      <Button
        :is-loading="props.isSaving"
        :is-unavailable="props.saveRefusal !== null"
        :unavailable-label="ui(props.saveRefusal)"
        @click="emit('save')"
      >
        <template #leading><Icon :icon="Save" :size="15" /></template>
        {{ ui('Save') }}
      </Button>
    </div>
  </div>
</template>
