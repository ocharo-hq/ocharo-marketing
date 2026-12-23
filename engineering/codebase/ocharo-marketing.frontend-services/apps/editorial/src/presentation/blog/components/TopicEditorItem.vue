<script setup lang="ts">
import { computed } from 'vue';
import { Trash2 } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import SaveConflictAlert from '@ocharomarketing/connect/SaveConflictAlert.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { TopicRow } from '../../../application/blog';
import type { TopicText } from '../../../domain/blog/BlogModels';

/** Renders one topic: its key, order and names in every language. */
defineOptions({ name: 'TopicEditorItem' });
const props = defineProps<{
  readonly row: TopicRow;
  /** Why the signed-in person cannot change topics. */
  readonly approvalRefusal: string | null;
}>();
const emit = defineEmits<{ save: []; remove: []; keep: []; take: [] }>();
const { t: ui } = useUiLocale();
const TranslatedLanguages = ['uz', 'ru'] as const;
/** The edits; a row always holds a topic. */
const topic = computed(() => props.row.form!);
/** Whether the texts are only read: a save of a topic needs approval access. */
const isReadOnly = computed(() => props.approvalRefusal !== null);
const id = computed(() => `topic-${props.row.id}`);
/** Whether someone else saved or deleted the topic under the edits. */
const hasChoice = computed(() => props.row.conflict !== null || props.row.isDeleted);
/** What the row holds that is not stored. */
const state = computed(() =>
  !props.row.saved ? 'New topic, not saved yet' : props.row.isDirty ? 'Unsaved changes' : null,
);

function setTranslation(language: string, field: keyof TopicText, value: string): void {
  const current = topic.value.translations?.[language] ?? { name: '', short: '', description: '' };
  topic.value.translations = { ...topic.value.translations, [language]: { ...current, [field]: value } };
}
function valueOf(event: Event): string {
  return (event.target as HTMLInputElement).value;
}
</script>

<template>
  <li class="panel">
    <SaveConflictAlert
      v-if="hasChoice"
      class="mb-4"
      :title="
        props.row.isDeleted
          ? 'Someone else deleted this topic after you opened it.'
          : 'Someone else saved this topic after you opened it.'
      "
      :description="
        props.row.isDeleted
          ? 'Your edits are still here. Keep mine creates the topic again with them. Take theirs drops the topic.'
          : undefined
      "
      :overlaps="props.row.isDeleted ? undefined : props.row.overlaps"
      :keep-refusal="props.approvalRefusal"
      :is-busy="props.row.isBusy"
      @keep="emit('keep')"
      @take="emit('take')"
    />
    <fieldset :disabled="props.row.isBusy" class="grid min-w-0 gap-3 border-0 p-0 md:grid-cols-[140px_1fr_1fr_90px]">
      <div>
        <label class="label" :for="`${id}-key`">{{ ui('Key') }}</label
        ><input
          :id="`${id}-key`"
          v-model="topic.key"
          class="field font-mono text-xs"
          :readonly="isReadOnly"
          :disabled="props.row.saved !== null"
        />
      </div>
      <div>
        <label class="label" :for="`${id}-name`">{{ ui('Name') }}</label
        ><input :id="`${id}-name`" v-model="topic.name" :readonly="isReadOnly" class="field" />
      </div>
      <div>
        <label class="label" :for="`${id}-short`">{{ ui('In navigation') }}</label
        ><input :id="`${id}-short`" v-model="topic.short" :readonly="isReadOnly" class="field" />
      </div>
      <div>
        <label class="label" :for="`${id}-order`">{{ ui('Order') }}</label
        ><input
          :id="`${id}-order`"
          v-model.number="topic.sortOrder"
          :readonly="isReadOnly"
          type="number"
          class="field"
        />
      </div>
      <div class="md:col-span-4">
        <label class="label" :for="`${id}-description`">{{ ui('Description') }}</label
        ><textarea
          :id="`${id}-description`"
          v-model="topic.description"
          :readonly="isReadOnly"
          rows="2"
          class="field"
        ></textarea>
      </div>
      <div
        v-for="language in TranslatedLanguages"
        :key="language"
        class="grid gap-3 rounded-xl bg-muted/50 p-3 md:col-span-4 md:grid-cols-[1fr_160px_2fr]"
      >
        <div>
          <label class="label" :for="`${id}-${language}-name`">{{ ui('Name (') }}{{ language }})</label>
          <input
            :id="`${id}-${language}-name`"
            :value="topic.translations?.[language]?.name ?? ''"
            class="field"
            :readonly="isReadOnly"
            @input="setTranslation(language, 'name', valueOf($event))"
          />
        </div>
        <div>
          <label class="label" :for="`${id}-${language}-short`">{{ ui('In navigation (') }}{{ language }})</label>
          <input
            :id="`${id}-${language}-short`"
            :value="topic.translations?.[language]?.short ?? ''"
            class="field"
            :readonly="isReadOnly"
            @input="setTranslation(language, 'short', valueOf($event))"
          />
        </div>
        <div>
          <label class="label" :for="`${id}-${language}-description`">{{ ui('Description (') }}{{ language }})</label>
          <input
            :id="`${id}-${language}-description`"
            :value="topic.translations?.[language]?.description ?? ''"
            class="field"
            :readonly="isReadOnly"
            @input="setTranslation(language, 'description', valueOf($event))"
          />
        </div>
      </div>
    </fieldset>
    <div class="mt-3 flex flex-wrap items-center gap-2">
      <p class="mr-auto text-xs font-semibold text-warning">{{ ui(state) }}</p>
      <!-- Outside the fieldset: a keyboard user's focus stays on Save while it runs. -->
      <Button
        :is-loading="props.row.isBusy"
        :is-unavailable="hasChoice || props.approvalRefusal !== null"
        :unavailable-label="ui(props.approvalRefusal ?? 'Choose which version to keep.')"
        @click="emit('save')"
        >{{ ui('Save') }}</Button
      >
      <Button
        variant="ghost"
        tone="danger"
        shape="square"
        class="pointer-coarse:size-11"
        :is-disabled="props.row.isBusy"
        :is-unavailable="props.row.saved !== null && props.approvalRefusal !== null"
        :unavailable-label="ui(props.approvalRefusal)"
        :aria-label="props.row.saved ? ui('Delete') : ui('Discard this new topic')"
        @click="emit('remove')"
        ><Icon :icon="Trash2" :size="14"
      /></Button>
    </div>
  </li>
</template>
