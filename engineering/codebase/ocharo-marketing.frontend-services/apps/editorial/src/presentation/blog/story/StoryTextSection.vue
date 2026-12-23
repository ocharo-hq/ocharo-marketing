<script setup lang="ts">
import { ArrowDown, ArrowUp, Plus, Trash2 } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ArticleInput } from '../../../domain/blog/BlogModels';
import SectionTextEditor from '../components/SectionTextEditor.vue';

/** Renders a story's headed sections: their order, text and cited sources. */
defineOptions({ name: 'StoryTextSection' });
const draft = defineModel<ArticleInput>('draft', { required: true });
const props = defineProps<{ readonly isLocked: boolean }>();
const { t: ui } = useUiLocale();

function toggleSource(index: number, source: number): void {
  const section = draft.value.sections[index];
  if (!section) return;
  const set = new Set(section.sourceIndexes ?? []);
  if (set.has(source)) set.delete(source);
  else set.add(source);
  section.sourceIndexes = set.size ? [...set].sort((a, b) => a - b) : null;
}
function moveSection(index: number, delta: number): void {
  const list = draft.value.sections;
  const target = index + delta;
  if (target < 0 || target >= list.length) return;
  const [item] = list.splice(index, 1);
  if (item) list.splice(target, 0, item);
}
</script>

<template>
  <section class="panel" aria-labelledby="sections">
    <div class="flex items-center justify-between">
      <h2 id="sections" class="font-editorial text-2xl">{{ ui('Sections') }}</h2>
      <button
        type="button"
        class="btn-outline"
        @click="draft.sections.push({ heading: '', paragraphs: [], list: null, sourceIndexes: null })"
      >
        <Icon :icon="Plus" :size="14" />{{ ui('Section') }}
      </button>
    </div>
    <ol class="mt-4 space-y-4">
      <li v-for="(section, index) in draft.sections" :key="index" class="rounded-xl border border-border p-4">
        <div class="flex items-center gap-2">
          <span class="w-6 text-xs text-muted-foreground">{{ index + 1 }}</span>
          <input
            v-model="section.heading"
            class="field font-semibold"
            :placeholder="ui('Section heading')"
            :aria-label="ui('Section heading')"
          />
          <Button
            size="sm"
            variant="ghost"
            tone="neutral"
            shape="square"
            class="shrink-0 pointer-coarse:size-11"
            :aria-label="ui('Move up')"
            @click="moveSection(index, -1)"
            ><Icon :icon="ArrowUp" :size="13"
          /></Button>
          <Button
            size="sm"
            variant="ghost"
            tone="neutral"
            shape="square"
            class="shrink-0 pointer-coarse:size-11"
            :aria-label="ui('Move down')"
            @click="moveSection(index, 1)"
            ><Icon :icon="ArrowDown" :size="13"
          /></Button>
          <Button
            size="sm"
            variant="ghost"
            tone="danger"
            shape="square"
            class="shrink-0 pointer-coarse:size-11"
            :aria-label="ui('Delete section')"
            @click="draft.sections.splice(index, 1)"
            ><Icon :icon="Trash2" :size="13"
          /></Button>
        </div>
        <SectionTextEditor
          :id="`p-${index}`"
          :section="section"
          :disabled="props.isLocked"
          @change="draft.sections[index] = $event"
        />
        <div v-if="draft.sources.length" class="mt-3 flex flex-wrap items-center gap-2 text-xs">
          <span class="text-muted-foreground">{{ ui('Sources:') }}</span>
          <button
            v-for="(source, s) in draft.sources"
            :key="s"
            type="button"
            :aria-pressed="section.sourceIndexes?.includes(s) ?? false"
            :class="[
              'chip',
              section.sourceIndexes?.includes(s) ? 'bg-primary-soft text-primary' : 'bg-muted text-muted-foreground',
            ]"
            @click="toggleSource(index, s)"
          >
            {{ s + 1 }}. {{ source.label.slice(0, 28) }}
          </button>
        </div>
      </li>
    </ol>
  </section>
</template>
