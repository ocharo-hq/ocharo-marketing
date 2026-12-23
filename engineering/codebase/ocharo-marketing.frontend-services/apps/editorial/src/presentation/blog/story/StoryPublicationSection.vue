<script setup lang="ts">
import { reactive } from 'vue';

import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ArticleInput } from '../../../domain/blog/BlogModels';
import TagsField from '../components/TagsField.vue';

/** Renders where a story is published, what it is about and the evidence behind it. */
defineOptions({ name: 'StoryPublicationSection' });
const draft = defineModel<ArticleInput>('draft', { required: true });
const props = defineProps<{ readonly isLocked: boolean }>();
const emit = defineEmits<{
  /** Fires when a tag field holds text that is not a tag yet, or no longer does. */
  pendingText: [isPending: boolean];
}>();
const { t: ui } = useUiLocale();

const TagFields = [
  { field: 'places', label: 'Places' },
  { field: 'techniques', label: 'Techniques' },
  { field: 'motifs', label: 'Motifs' },
  { field: 'occasions', label: 'Occasions' },
  { field: 'textileSlugs', label: 'Related textiles (addresses)' },
] as const;
const ObjectFields = [
  'objectId',
  'collection',
  'place',
  'period',
  'materials',
  'technique',
  'dimensions',
  'maker',
  'attributionNote',
] as const;
const ProvenanceFields = ['kind', 'credit', 'rights', 'sourceUrl'] as const;
const pending = reactive(new Set<string>());

function setPending(field: string, isPending: boolean): void {
  if (isPending) pending.add(field);
  else pending.delete(field);
  emit('pendingText', pending.size > 0);
}
function addObjectRecord(): void {
  draft.value.textile = {
    objectId: '',
    collection: '',
    place: '',
    period: '',
    materials: '',
    technique: '',
    dimensions: null,
    maker: null,
    attributionNote: null,
  };
}
</script>

<template>
  <section class="panel" aria-labelledby="publication-meta">
    <h2 id="publication-meta" class="font-editorial text-2xl">{{ ui('Publication & provenance') }}</h2>
    <div class="mt-4 grid gap-4 sm:grid-cols-2">
      <label class="label"
        >{{ ui('Publication')
        }}<MarketingSelect
          v-model="draft.publication"
          :label="ui('Publication')"
          :options="[
            { value: 'blog' as const, label: 'Ocharo Blog' },
            { value: 'atlas' as const, label: 'Ocharo Atlas' },
            { value: 'wear' as const, label: 'Ocharo Wear' },
          ]"
          :disabled="props.isLocked"
          @update:model-value="draft.kind = draft.publication === 'wear' ? 'guide' : 'story'"
      /></label>
      <label class="label"
        >{{ ui('Content type')
        }}<MarketingSelect
          v-model="draft.kind"
          :label="ui('Content type')"
          :options="[
            { value: 'story' as const, label: ui('Story') },
            { value: 'textile' as const, label: ui('Textile object') },
            { value: 'archive' as const, label: ui('Archive encounter') },
            { value: 'guide' as const, label: ui('Guide') },
          ]"
          :disabled="props.isLocked"
      /></label>
      <TagsField
        v-for="{ field, label } in TagFields"
        :id="`story-${field}`"
        :key="field"
        :model-value="draft[field] ?? []"
        :label="label"
        :is-disabled="props.isLocked"
        @update:model-value="draft[field] = $event"
        @pending-text="setPending(field, $event)"
      />
    </div>
    <button v-if="!draft.textile" type="button" class="btn-ghost mt-3" @click="addObjectRecord">
      {{ ui('Add object record') }}
    </button>
    <div v-if="draft.textile" class="mt-4 grid gap-3 sm:grid-cols-2">
      <label v-for="field in ObjectFields" :key="field" class="label"
        >{{ ui(field) }}<input v-model="draft.textile[field]" class="field"
      /></label>
    </div>
    <button
      v-if="!draft.imageProvenance"
      type="button"
      class="btn-ghost mt-3"
      @click="draft.imageProvenance = { kind: 'photograph', credit: '', rights: '', sourceUrl: '' }"
    >
      {{ ui('Add image provenance') }}
    </button>
    <div v-if="draft.imageProvenance" class="mt-4 grid gap-3 sm:grid-cols-2">
      <label v-for="field in ProvenanceFields" :key="field" class="label"
        >{{ ui(field) }}<input v-model="draft.imageProvenance[field]" class="field"
      /></label>
    </div>
    <p class="mt-3 text-xs text-muted-foreground">
      {{ ui('Record uncertainty in the attribution note. Every save retains this metadata in its revision.') }}
    </p>
  </section>
</template>
