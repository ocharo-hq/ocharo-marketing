<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { Archive, CalendarClock, Eye, Send, Undo2 } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ArticleDetail } from '../../../domain/blog/BlogModels';
import { scheduleTimeRefusal, schedulingRefusal } from '../../../domain/blog/BlogRules';

/** Defines props for the acts that move a story on and off the site. */
interface StoryPublishingPanelProps {
  /** The stored story; `null` until its first save. */
  readonly detail: ArticleDetail | null;
  /** What the story still lacks before it can go live. */
  readonly blockers: readonly string[];
  /** Why the API would refuse the story as it is, one sentence each. */
  readonly refusals: readonly string[];
  /** Why an archived story cannot come back. */
  readonly returnRefusal: string | null;
  /** Why the signed-in person cannot publish. */
  readonly approvalRefusal: string | null;
  readonly hasUnsavedEdits: boolean;
  readonly isBusy: boolean;
  readonly previewUrl: string | null;
}

/** Renders a story's publishing acts and why each one is not available. */
defineOptions({ name: 'StoryPublishingPanel' });
const props = defineProps<StoryPublishingPanelProps>();
const emit = defineEmits<{ publish: []; schedule: [wallTime: string]; unpublish: []; archive: [] }>();
const { t: ui, formatWhen } = useUiLocale();
const scheduleAt = ref('');
/** Why the chosen time was refused, until another is chosen. */
const timeRefusal = ref<string | null>(null);
const status = computed(() => props.detail?.document.status ?? 'draft');
const cannotSchedule = computed(() => schedulingRefusal(status.value));
/** Why no act runs now. */
const held = computed(() => {
  if (!props.detail) return 'Save as a draft first.';
  if (props.approvalRefusal) return props.approvalRefusal;
  if (props.isBusy) return 'Wait for the last action to finish.';
  return props.hasUnsavedEdits ? 'Save changes before publishing actions.' : null;
});
/** Why the story itself cannot go live. */
const incomplete = computed(
  () => (props.blockers.length ? 'Add what is missing first.' : null) ?? props.refusals[0] ?? props.returnRefusal,
);
const publishRefusal = computed(
  () => held.value ?? (status.value === 'published' ? 'This story is live already.' : incomplete.value),
);
const unpublishRefusal = computed(
  () => held.value ?? (status.value === 'draft' ? 'This story is a draft already.' : props.returnRefusal),
);
const archiveRefusal = computed(
  () => held.value ?? (status.value === 'archived' ? 'This story is archived already.' : null),
);
const scheduleRefusal = computed(
  () => held.value ?? cannotSchedule.value ?? incomplete.value ?? (scheduleAt.value ? null : 'Choose a date and time.'),
);
watch(scheduleAt, () => (timeRefusal.value = null));

/** Asks for the schedule unless its time has passed. */
function schedule(): void {
  timeRefusal.value = scheduleTimeRefusal(TashkentExtensions.toInstant(scheduleAt.value));
  if (!timeRefusal.value) emit('schedule', scheduleAt.value);
}
</script>

<template>
  <section class="panel" aria-labelledby="publishing">
    <h2 id="publishing" class="font-editorial text-2xl">{{ ui('Publication') }}</h2>
    <p
      v-if="props.detail?.scheduleRefusal"
      role="alert"
      class="mt-3 rounded-lg bg-destructive-soft px-3 py-2 text-sm text-destructive-soft-foreground"
    >
      {{ ui('This story stays off the site when its time comes.') }} {{ props.detail.scheduleRefusal }}
    </p>
    <p
      v-if="props.blockers.length"
      class="mt-3 rounded-lg bg-warning-soft px-3 py-2 text-sm text-warning-soft-foreground"
    >
      {{ ui('Add before publishing:') }} {{ props.blockers.map((blocker) => ui(blocker)).join(', ') }}.
    </p>
    <ul
      v-if="props.refusals.length || props.returnRefusal"
      class="mt-3 space-y-1 rounded-lg bg-warning-soft px-3 py-2 text-sm text-warning-soft-foreground"
    >
      <li v-for="refusal in props.refusals" :key="refusal">{{ ui(refusal) }}</li>
      <li v-if="props.returnRefusal">{{ ui(props.returnRefusal) }}</li>
    </ul>
    <p v-if="!props.detail" class="mt-3 text-sm text-muted-foreground">{{ ui('Save as a draft first.') }}</p>
    <p v-else-if="props.approvalRefusal" class="mt-3 text-sm text-warning">{{ ui(props.approvalRefusal) }}</p>
    <p v-else-if="props.hasUnsavedEdits" class="mt-3 text-sm text-warning">
      {{ ui('Save changes before publishing actions.') }}
    </p>
    <!-- Unavailable acts stay focusable: the focus returns to the act that ran, and each says why it is off. -->
    <div class="mt-4 flex flex-wrap gap-2">
      <Button
        :is-unavailable="publishRefusal !== null"
        :unavailable-label="ui(publishRefusal)"
        @click="emit('publish')"
      >
        <template #leading><Icon :icon="Send" :size="14" /></template>
        {{ ui('Publish now') }}
      </Button>
      <a v-if="props.previewUrl" :href="props.previewUrl" target="_blank" rel="noopener" class="btn-outline"
        ><Icon :icon="Eye" :size="14" />{{ ui('View') }}</a
      >
      <template v-if="props.detail">
        <Button
          variant="outline"
          :is-unavailable="unpublishRefusal !== null"
          :unavailable-label="ui(unpublishRefusal)"
          @click="emit('unpublish')"
        >
          <template #leading><Icon :icon="Undo2" :size="14" /></template>
          {{ ui('Move to draft') }}
        </Button>
        <Button
          variant="ghost"
          tone="neutral"
          :is-unavailable="archiveRefusal !== null"
          :unavailable-label="ui(archiveRefusal)"
          @click="emit('archive')"
        >
          <template #leading><Icon :icon="Archive" :size="14" /></template>
          {{ ui('Archive') }}
        </Button>
      </template>
    </div>
    <div class="mt-4 flex flex-wrap items-end gap-2">
      <div>
        <label class="label" for="when">{{ ui('Schedule (Tashkent time)') }}</label>
        <input
          id="when"
          v-model="scheduleAt"
          type="datetime-local"
          class="field"
          :disabled="cannotSchedule !== null || props.isBusy"
          :aria-invalid="timeRefusal ? true : undefined"
          :aria-describedby="cannotSchedule || timeRefusal ? 'when-refusal' : undefined"
        />
      </div>
      <Button
        variant="outline"
        :is-unavailable="scheduleRefusal !== null"
        :unavailable-label="ui(scheduleRefusal)"
        @click="schedule"
      >
        <template #leading><Icon :icon="CalendarClock" :size="14" /></template>
        {{ ui('Schedule') }}
      </Button>
    </div>
    <p v-if="timeRefusal" id="when-refusal" role="alert" class="mt-2 text-xs text-destructive">
      {{ ui(timeRefusal) }}
    </p>
    <p v-else-if="cannotSchedule" id="when-refusal" class="mt-2 text-xs text-muted-foreground">
      {{ ui(cannotSchedule) }}
    </p>
    <p v-if="props.detail?.document.publishAt" class="mt-2 text-xs text-muted-foreground">
      {{ ui('Planned:') }} {{ formatWhen(props.detail.document.publishAt) }}
    </p>
  </section>
</template>
